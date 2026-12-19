using System.IO.Enumeration;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Netfds.Core.Abstractions;
using Netfds.Core.Domain;
using Netfds.Core.Models;
using Netfds.Infrastructure.Data;
using Netfds.Infrastructure.Jobs;

namespace Netfds.Infrastructure.Import;

public sealed record GitHubSourcePayload(Guid SourceId);

public sealed class GitHubSourceJobHandler(
    NetfdsDbContext db,
    GitHubReleaseClient github,
    IApkImportService importer,
    IRepositoryPublisher publisher,
    IJobQueue jobs) : IJobHandler
{
    public const string JobType = "github-release";
    public string Type => JobType;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task HandleAsync(BackgroundJob job, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<GitHubSourcePayload>(job.PayloadJson, JsonOptions)
            ?? throw new InvalidOperationException("GitHub source payload is invalid.");
        var source = await db.ImportSources
            .Include(x => x.Repository)
            .Include(x => x.App)
            .SingleOrDefaultAsync(x => x.Id == payload.SourceId, cancellationToken)
            ?? throw new InvalidOperationException($"Import source {payload.SourceId} was not found.");
        if (!source.IsEnabled)
        {
            return;
        }

        var config = JsonSerializer.Deserialize<GitHubSourceConfig>(source.ConfigJson, JsonOptions)
            ?? throw new InvalidOperationException("GitHub source configuration is invalid.");
        if (string.IsNullOrWhiteSpace(config.Owner) || string.IsNullOrWhiteSpace(config.Repository))
        {
            throw new InvalidOperationException("GitHub source owner/repository is missing.");
        }

        var run = new ImportSourceRun { ImportSourceId = source.Id, StartedAt = DateTimeOffset.UtcNow };
        db.ImportSourceRuns.Add(run);
        await db.SaveChangesAsync(cancellationToken);

        try
        {
            var releases = await github.GetReleasesAsync(config.Owner, config.Repository, source.LastETag, cancellationToken);
            source.LastETag = releases.ETag;
            var retaggedPublished = false;
            var skippedExisting = 0;
            var oversizedAssets = new List<string>();
            if (!releases.NotModified)
            {
                var imported = 0;
                var skipped = 0;
                var selectedReleases = releases.Releases
                    .Where(x => !x.Draft && (!x.Prerelease || config.IncludePrerelease))
                    .Take(Math.Max(1, config.MaxReleases));
                foreach (var release in selectedReleases)
                {
                    var releaseChannels = release.Prerelease && config.TreatPrereleaseAsBeta
                        ? new[] { ReleaseChannelKeys.Beta }
                        : null;
                    foreach (var asset in release.Assets.Where(x => Matches(config.AssetPattern, x.Name)))
                    {
                        if (imported >= config.MaxAssetsPerRun)
                        {
                            break;
                        }

                        if (asset.Size > config.MaxAssetBytes)
                        {
                            oversizedAssets.Add($"{asset.Name} ({FormatSize(asset.Size)})");
                            skipped++;
                            continue;
                        }

                        var existing = await db.AppVersions
                            .FirstOrDefaultAsync(x => x.SourceUrl == asset.BrowserDownloadUrl, cancellationToken);
                        if (existing is not null)
                        {
                            if (releaseChannels is not null && AddMissingChannels(existing, releaseChannels))
                            {
                                retaggedPublished |= existing.IsPublished;
                            }

                            skippedExisting++;
                            skipped++;
                            continue;
                        }

                        var bytes = await github.DownloadAssetAsync(asset.BrowserDownloadUrl, config.MaxAssetBytes, cancellationToken);
                        await using var stream = new MemoryStream(bytes, writable: false);
                        var result = await importer.ImportAsync(
                            source.RepositoryId,
                            stream,
                            asset.Name,
                            publishImmediately: source.AutoPublish,
                            sourceUrl: asset.BrowserDownloadUrl,
                            releaseChannels: releaseChannels,
                            cancellationToken: cancellationToken);
                        imported++;
                        await jobs.UpdateProgressAsync(job.Id, $"Imported {result.PackageName} {result.VersionCode} ({imported})", cancellationToken);

                        if (result.AppCreated && config.AutoCreateApps)
                        {
                            await ApplyMetadataAsync(source.RepositoryId, result.AppId, config, cancellationToken);
                        }
                    }
                }

                run.Imported = imported;
                run.Skipped = skipped;
                source.LastSeenReleaseId = releases.Releases.FirstOrDefault()?.Id.ToString();
            }

            run.Status = oversizedAssets.Count > 0 ? JobStatus.CompletedWithWarnings : JobStatus.Succeeded;
            run.Message = releases.NotModified ? "No changes." : BuildSummary(run.Imported, skippedExisting, oversizedAssets, config.MaxAssetBytes);
            source.LastRunAt = DateTimeOffset.UtcNow;
            source.NextRunAtMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + (source.IntervalMinutes * 60_000L);
            run.FinishedAt = DateTimeOffset.UtcNow;
            await db.SaveChangesAsync(cancellationToken);

            if (run.Status == JobStatus.CompletedWithWarnings)
            {
                await jobs.CompleteWithWarningsAsync(job.Id, run.Message!, cancellationToken);
            }
            else
            {
                await jobs.UpdateProgressAsync(job.Id, run.Message!, cancellationToken);
            }

            if (retaggedPublished)
            {
                await publisher.PublishAsync(source.RepositoryId, "github-beta-retag", cancellationToken);
            }
        }
        catch (Exception ex)
        {
            run.Status = JobStatus.Failed;
            run.Error = ex.ToString();
            run.FinishedAt = DateTimeOffset.UtcNow;
            source.LastRunAt = DateTimeOffset.UtcNow;
            source.NextRunAtMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + (source.IntervalMinutes * 60_000L);
            await db.SaveChangesAsync(CancellationToken.None);
            throw;
        }
    }

    private async Task ApplyMetadataAsync(Guid repositoryId, Guid appId, GitHubSourceConfig config, CancellationToken cancellationToken)
    {
        var app = await db.Apps.SingleOrDefaultAsync(x => x.Id == appId && x.RepositoryId == repositoryId, cancellationToken);
        if (app is null)
        {
            return;
        }

        var info = await github.GetRepositoryAsync(config.Owner, config.Repository, cancellationToken);
        if (info is null)
        {
            return;
        }

        if (!string.IsNullOrWhiteSpace(info.Description) && LocalizedText.Resolve(app.SummaryJson, "en-US") is null)
        {
            app.SummaryJson = LocalizedText.ToJson("en-US", info.Description);
        }

        app.WebSite ??= info.Homepage ?? info.HtmlUrl;
        app.SourceCode ??= info.HtmlUrl;
        app.IssueTracker ??= info.HtmlUrl is null ? null : $"{info.HtmlUrl.TrimEnd('/')}/issues";
        if (!string.IsNullOrWhiteSpace(info.License?.SpdxId) && info.License.SpdxId != "NOASSERTION")
        {
            app.License ??= info.License.SpdxId;
        }

        app.UpdatedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
    }

    private static bool AddMissingChannels(AppVersion version, IEnumerable<string> channels)
    {
        var existing = JsonValue.DeserializeList(version.ReleaseChannelsJson);
        var canonical = ReleaseChannelKeys.Canonicalize(existing);
        var changed = !canonical.SequenceEqual(existing, StringComparer.Ordinal);
        foreach (var channel in channels)
        {
            var value = ReleaseChannelKeys.Canonicalize(channel);
            if (canonical.Contains(value, StringComparer.Ordinal))
            {
                continue;
            }

            canonical.Add(value);
            changed = true;
        }

        if (changed)
        {
            version.ReleaseChannelsJson = JsonValue.SerializeList(canonical);
        }

        return changed;
    }

    private static string BuildSummary(int imported, int skippedExisting, IReadOnlyList<string> oversizedAssets, long maxAssetBytes)
    {
        var details = new List<string>();
        if (skippedExisting > 0)
        {
            details.Add($"{skippedExisting} already imported");
        }

        if (oversizedAssets.Count > 0)
        {
            var listed = string.Join(", ", oversizedAssets.Take(3));
            if (oversizedAssets.Count > 3)
            {
                listed += $" and {oversizedAssets.Count - 3} more";
            }

            details.Add($"{listed} over the {FormatSize(maxAssetBytes)} limit");
        }

        if (details.Count == 0)
        {
            return $"Imported {imported}.";
        }

        return $"Imported {imported}, skipped {skippedExisting + oversizedAssets.Count} ({string.Join("; ", details)}).";
    }

    private static string FormatSize(long bytes)
    {
        const double MiB = 1024d * 1024d;
        return bytes >= MiB ? $"{bytes / MiB:0.#} MB" : $"{bytes / 1024d:0.#} KB";
    }

    private static bool Matches(string patterns, string name)
    {
        foreach (var pattern in patterns.Split([';', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (FileSystemName.MatchesSimpleExpression(pattern, name, ignoreCase: true))
            {
                return true;
            }
        }

        return false;
    }
}
