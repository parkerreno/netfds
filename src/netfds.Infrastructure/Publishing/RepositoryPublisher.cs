using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Netfds.Core.Abstractions;
using Netfds.Core.Configuration;
using Netfds.Core.Domain;
using Netfds.Infrastructure.Data;

namespace Netfds.Infrastructure.Publishing;

public sealed class RepositoryPublisher(
    NetfdsDbContext db,
    IIndexV2Builder indexBuilder,
    IJarSigner jarSigner,
    ISigningKeyService signingKeys,
    IBlobStore blobStore,
    IOptions<StorageOptions> storageOptions,
    IOptions<NetfdsOptions> netfdsOptions,
    ILogger<RepositoryPublisher> logger) : IRepositoryPublisher
{
    private static readonly ConcurrentDictionary<Guid, SemaphoreSlim> Locks = new();

    public async Task PublishAsync(Guid repositoryId, string trigger, CancellationToken cancellationToken = default)
    {
        var gate = Locks.GetOrAdd(repositoryId, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken);
        try
        {
            await PublishCoreAsync(repositoryId, trigger, cancellationToken);
        }
        finally
        {
            gate.Release();
        }
    }

    public string GetRepositoryRoot(Guid repositoryId)
    {
        return Path.Combine(Path.GetFullPath(storageOptions.Value.RepoDirectory), repositoryId.ToString("N"));
    }

    public string? GetCurrentVersionDirectory(Guid repositoryId)
    {
        var root = GetRepositoryRoot(repositoryId);
        var pointer = Path.Combine(root, "current");
        if (!File.Exists(pointer))
        {
            return null;
        }

        var version = File.ReadAllText(pointer).Trim();
        if (string.IsNullOrWhiteSpace(version) || version.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            return null;
        }

        var path = Path.Combine(root, version);
        return Directory.Exists(path) ? path : null;
    }

    private async Task PublishCoreAsync(Guid repositoryId, string trigger, CancellationToken cancellationToken)
    {
        var repository = await db.Repositories.SingleOrDefaultAsync(x => x.Id == repositoryId, cancellationToken)
            ?? throw new InvalidOperationException($"Repository {repositoryId} was not found.");
        var signingKey = await db.SigningKeys.FirstOrDefaultAsync(x => x.RepositoryId == repositoryId && x.IsActive, cancellationToken)
            ?? throw new InvalidOperationException($"Repository '{repository.Slug}' has no signing key.");

        var root = GetRepositoryRoot(repositoryId);
        Directory.CreateDirectory(root);
        var timestamp = Math.Max(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), repository.Timestamp + 1);
        var staging = Path.Combine(root, $".staging-{Guid.CreateVersion7():N}");
        Directory.CreateDirectory(staging);

        repository.PublishState = RepositoryPublishState.Publishing;
        await db.SaveChangesAsync(cancellationToken);

        try
        {
            var build = await indexBuilder.BuildAsync(repositoryId, staging, timestamp, cancellationToken);
            CopyRepoFiles(build.Files, staging);
            var (entrySha256, entrySize) = await AddIndexDiffsAsync(repositoryId, build, staging, cancellationToken);

            var signingMaterial = await signingKeys.GetMaterialAsync(signingKey, cancellationToken);
            await using (var entry = File.OpenRead(build.EntryPath))
            await using (var jar = new FileStream(Path.Combine(staging, "entry.jar"), FileMode.Create, FileAccess.Write, FileShare.None))
            {
                await jarSigner.CreateSignedJarAsync(entry, "entry.json", signingMaterial, jar, cancellationToken);
            }

            var versionDirectory = Path.Combine(root, timestamp.ToString());
            if (Directory.Exists(versionDirectory))
            {
                Directory.Delete(versionDirectory, recursive: true);
            }

            Directory.Move(staging, versionDirectory);

            var pointerTemp = Path.Combine(root, $"current-{Guid.CreateVersion7():N}");
            await File.WriteAllTextAsync(pointerTemp, timestamp.ToString(), cancellationToken);
            File.Move(pointerTemp, Path.Combine(root, "current"), overwrite: true);

            var snapshot = new RepositorySnapshot
            {
                RepositoryId = repositoryId,
                Timestamp = timestamp,
                IndexSha256 = build.IndexSha256,
                IndexSize = build.IndexSize,
                EntrySha256 = entrySha256,
                EntrySize = entrySize,
                NumPackages = build.NumPackages,
                OutputDirectory = versionDirectory,
                Status = "Published",
                PublishedAt = DateTimeOffset.UtcNow,
            };
            db.RepositorySnapshots.Add(snapshot);
            repository.Timestamp = timestamp;
            repository.LastPublishedAt = DateTimeOffset.UtcNow;
            repository.PublishState = RepositoryPublishState.Idle;
            repository.UpdatedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(cancellationToken);

            CleanupOldVersions(root, timestamp);
            logger.LogInformation("Published repository {RepositoryId} at timestamp {Timestamp} ({Trigger})", repositoryId, timestamp, trigger);
        }
        catch
        {
            repository.PublishState = RepositoryPublishState.Failed;
            await db.SaveChangesAsync(CancellationToken.None);
            if (Directory.Exists(staging))
            {
                Directory.Delete(staging, recursive: true);
            }

            throw;
        }
    }

    private async Task<(string Sha256, long Size)> AddIndexDiffsAsync(
        Guid repositoryId,
        IndexBuildResult build,
        string staging,
        CancellationToken cancellationToken)
    {
        var previous = await db.RepositorySnapshots
            .AsNoTracking()
            .Where(x => x.RepositoryId == repositoryId && x.Status == "Published")
            .OrderByDescending(x => x.Timestamp)
            .Take(Math.Max(0, netfdsOptions.Value.KeepIndexDiffs))
            .ToListAsync(cancellationToken);

        var entryNode = JsonNode.Parse(await File.ReadAllTextAsync(build.EntryPath, cancellationToken))?.AsObject()
            ?? throw new InvalidDataException("entry.json is invalid.");
        var diffObject = new JsonObject();
        if (previous.Count > 0)
        {
            var diffDirectory = Path.Combine(staging, "diff");
            Directory.CreateDirectory(diffDirectory);
            var newIndexNode = JsonNode.Parse(await File.ReadAllBytesAsync(build.IndexPath, cancellationToken));
            foreach (var snapshot in previous)
            {
                var oldIndexPath = Path.Combine(snapshot.OutputDirectory, "index-v2.json");
                if (!File.Exists(oldIndexPath))
                {
                    continue;
                }

                var oldIndexNode = JsonNode.Parse(await File.ReadAllBytesAsync(oldIndexPath, cancellationToken));
                var diff = DiffNodes(oldIndexNode, newIndexNode) ?? new JsonObject();
                var diffJson = diff.ToJsonString(JsonSerializerOptions);
                var diffPath = Path.Combine(diffDirectory, $"{snapshot.Timestamp}.json");
                await File.WriteAllTextAsync(diffPath, diffJson, cancellationToken);
                var diffBytes = await File.ReadAllBytesAsync(diffPath, cancellationToken);
                var packageCount = diff is JsonObject diffObjectValue && diffObjectValue["packages"] is JsonObject packages
                    ? packages.Count
                    : 0;
                diffObject[snapshot.Timestamp.ToString()] = new JsonObject
                {
                    ["name"] = $"/diff/{snapshot.Timestamp}.json",
                    ["sha256"] = Convert.ToHexStringLower(SHA256.HashData(diffBytes)),
                    ["size"] = diffBytes.Length,
                    ["numPackages"] = packageCount,
                };
            }
        }

        entryNode["diffs"] = diffObject;
        var entryJson = entryNode.ToJsonString(JsonSerializerOptions);
        await File.WriteAllTextAsync(build.EntryPath, entryJson, cancellationToken);
        var entryBytes = await File.ReadAllBytesAsync(build.EntryPath, cancellationToken);
        return (Convert.ToHexStringLower(SHA256.HashData(entryBytes)), entryBytes.Length);
    }

    private static readonly JsonSerializerOptions JsonSerializerOptions = new(JsonSerializerDefaults.Web)
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static JsonNode? DiffNodes(JsonNode? source, JsonNode? target)
    {
        if (source is JsonObject sourceObject && target is JsonObject targetObject)
        {
            var result = new JsonObject();
            foreach (var (key, value) in sourceObject)
            {
                if (!targetObject.ContainsKey(key))
                {
                    result[key] = null;
                }
            }

            foreach (var (key, value) in targetObject)
            {
                if (!sourceObject.TryGetPropertyValue(key, out var oldValue))
                {
                    result[key] = value?.DeepClone();
                }
                else if (!JsonNode.DeepEquals(oldValue, value))
                {
                    result[key] = DiffNodes(oldValue, value);
                }
            }

            return result;
        }

        return target?.DeepClone();
    }

    private void CopyRepoFiles(IReadOnlyList<RepoFilePlan> files, string staging)
    {
        foreach (var file in files.DistinctBy(x => x.RelativePath, StringComparer.OrdinalIgnoreCase))
        {
            var source = blobStore.GetFullPath(file.Sha256);
            if (!File.Exists(source))
            {
                throw new FileNotFoundException($"Blob {file.Sha256} is missing.", source);
            }

            var target = Path.Combine(staging, file.RelativePath.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            if (!File.Exists(target))
            {
                File.Copy(source, target, overwrite: true);
            }
        }
    }

    private void CleanupOldVersions(string root, long currentTimestamp)
    {
        var keep = Math.Max(1, netfdsOptions.Value.RetainOutputVersions);
        var versions = Directory.EnumerateDirectories(root)
            .Where(x => long.TryParse(Path.GetFileName(x), out _))
            .OrderByDescending(x => long.Parse(Path.GetFileName(x)))
            .ToList();

        foreach (var directory in versions.Skip(keep))
        {
            if (long.Parse(Path.GetFileName(directory)) == currentTimestamp)
            {
                continue;
            }

            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Could not delete old repository output directory {Directory}", directory);
            }
        }
    }
}
