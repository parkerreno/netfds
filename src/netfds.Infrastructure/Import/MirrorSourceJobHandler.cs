using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Netfds.Core.Abstractions;
using Netfds.Core.Domain;
using Netfds.Core.Fdroid;
using Netfds.Core.Models;
using Netfds.Infrastructure.Data;
using Netfds.Infrastructure.Jobs;

namespace Netfds.Infrastructure.Import;

public sealed record MirrorSourcePayload(Guid SourceId);

public sealed class MirrorSourceJobHandler(
    NetfdsDbContext db,
    RemoteRepoClient remote,
    IApkImportService importer,
    IBlobService blobs,
    IRepositoryPublisher publisher,
    IJobQueue jobs) : IJobHandler
{
    public const string JobType = "mirror-source";
    public string Type => JobType;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task HandleAsync(BackgroundJob job, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<MirrorSourcePayload>(job.PayloadJson, JsonOptions)
            ?? throw new InvalidOperationException("Mirror source payload is invalid.");
        var source = await db.ImportSources.SingleOrDefaultAsync(x => x.Id == payload.SourceId, cancellationToken)
            ?? throw new InvalidOperationException($"Import source {payload.SourceId} was not found.");
        if (!source.IsEnabled)
        {
            return;
        }

        var config = JsonSerializer.Deserialize<MirrorSourceConfig>(source.ConfigJson, JsonOptions)
            ?? throw new InvalidOperationException("Mirror source configuration is invalid.");
        if (string.IsNullOrWhiteSpace(config.Url))
        {
            throw new InvalidOperationException("Mirror source URL is missing.");
        }

        var run = new ImportSourceRun { ImportSourceId = source.Id, StartedAt = DateTimeOffset.UtcNow };
        db.ImportSourceRuns.Add(run);
        await db.SaveChangesAsync(cancellationToken);

        try
        {
            var repo = await remote.LoadAsync(config.Url, config.Fingerprint, cancellationToken);
            source.LastETag = repo.Fingerprint;
            var packages = repo.Index.Packages
                .Where(x => config.Packages.Count == 0 || config.Packages.Contains(x.Key, StringComparer.Ordinal))
                .OrderBy(x => x.Key, StringComparer.Ordinal)
                .Take(Math.Max(1, config.MaxPackages))
                .ToList();

            foreach (var (packageName, package) in packages)
            {
                var versions = config.LatestOnly
                    ? package.Versions.Values.OrderByDescending(x => x.Manifest.VersionCode).Take(1)
                    : package.Versions.Values.OrderBy(x => x.Manifest.VersionCode);

                foreach (var version in versions)
                {
                    if (string.IsNullOrWhiteSpace(version.File.Name) || string.IsNullOrWhiteSpace(version.File.Sha256))
                    {
                        run.Skipped++;
                        continue;
                    }

                    var localVersion = await db.AppVersions
                        .Include(x => x.App)
                        .FirstOrDefaultAsync(x => x.Sha256 == version.File.Sha256 && x.App!.RepositoryId == source.RepositoryId, cancellationToken);
                    App app;
                    if (localVersion?.App is not null)
                    {
                        app = await db.Apps
                            .Include(x => x.Versions)
                            .Include(x => x.Screenshots)
                            .Include(x => x.CategoryLinks)
                            .SingleAsync(x => x.Id == localVersion.AppId, cancellationToken);
                        localVersion = app.Versions.FirstOrDefault(x => x.Id == localVersion.Id);
                        run.Skipped++;
                    }
                    else
                    {
                        var fileUrl = $"{repo.BaseUrl}/{version.File.Name.TrimStart('/')}";
                        var bytes = await remote.DownloadAsync(fileUrl, 300 * 1024 * 1024, cancellationToken);
                        if (version.File.Size is > 0 && bytes.Length != version.File.Size)
                        {
                            throw new InvalidDataException($"{packageName}: APK size mismatch.");
                        }

                        var actualSha = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes));
                        if (!string.Equals(actualSha, version.File.Sha256, StringComparison.OrdinalIgnoreCase))
                        {
                            throw new InvalidDataException($"{packageName}: APK SHA-256 mismatch.");
                        }

                        await using var stream = new MemoryStream(bytes, writable: false);
                        var result = await importer.ImportAsync(
                            source.RepositoryId,
                            stream,
                            Path.GetFileName(version.File.Name),
                            publishImmediately: false,
                            sourceUrl: fileUrl,
                            cancellationToken: cancellationToken);
                        app = await db.Apps
                            .Include(x => x.Versions)
                            .Include(x => x.Screenshots)
                            .Include(x => x.CategoryLinks)
                            .SingleAsync(x => x.Id == result.AppId, cancellationToken);
                        localVersion = app.Versions.Single(x => x.Id == result.VersionId);
                        run.Imported++;
                        await jobs.UpdateProgressAsync(job.Id, $"Imported {packageName} {version.Manifest.VersionCode}", cancellationToken);
                    }

                    await ApplyMetadataAsync(source, app, package, version, repo, cancellationToken);
                    localVersion ??= app.Versions.FirstOrDefault(x => x.Sha256 == version.File.Sha256);
                    if (localVersion is not null)
                    {
                        localVersion.VersionName = version.Manifest.VersionName;
                        localVersion.WhatsNewJson = LocalizedText.Serialize(version.WhatsNew);
                        localVersion.ReleaseChannelsJson = JsonValue.SerializeList(version.ReleaseChannels);
                        localVersion.AntiFeaturesJson = SerializeAntiFeatures(version.AntiFeatures);
                        localVersion.IsPublished = source.AutoPublish;
                        localVersion.IsDraft = !source.AutoPublish;
                    }

                    if (source.AutoPublish)
                    {
                        app.IsPublished = true;
                    }

                    await db.SaveChangesAsync(cancellationToken);
                }
            }

            run.Status = JobStatus.Succeeded;
            run.Message = $"Imported {run.Imported}, skipped {run.Skipped}.";
            run.FinishedAt = DateTimeOffset.UtcNow;
            source.LastRunAt = DateTimeOffset.UtcNow;
            source.NextRunAtMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() + (source.IntervalMinutes * 60_000L);
            await db.SaveChangesAsync(cancellationToken);

            await jobs.UpdateProgressAsync(job.Id, run.Message!, cancellationToken);

            if (source.AutoPublish && run.Imported > 0)
            {
                await publisher.PublishAsync(source.RepositoryId, "mirror-import", cancellationToken);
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

    private async Task ApplyMetadataAsync(
        ImportSource source,
        App app,
        PackageV2 package,
        PackageVersionV2 version,
        RemoteRepo repo,
        CancellationToken cancellationToken)
    {
        var metadata = package.Metadata;
        if (metadata.Name is { Count: > 0 })
        {
            app.NameJson = LocalizedText.Serialize(metadata.Name);
            app.DefaultName = metadata.Name.Values.FirstOrDefault() ?? app.DefaultName;
        }

        if (metadata.Summary is { Count: > 0 })
        {
            app.SummaryJson = LocalizedText.Serialize(metadata.Summary);
        }

        if (metadata.Description is { Count: > 0 })
        {
            app.DescriptionJson = LocalizedText.Serialize(metadata.Description);
        }

        app.License = metadata.License ?? app.License;
        app.SourceCode = metadata.SourceCode ?? app.SourceCode;
        app.IssueTracker = metadata.IssueTracker ?? app.IssueTracker;
        app.Changelog = metadata.Changelog ?? app.Changelog;
        app.WebSite = metadata.WebSite ?? app.WebSite;
        app.Translation = metadata.Translation ?? app.Translation;
        app.AuthorName = metadata.AuthorName ?? app.AuthorName;
        app.AuthorEmail = metadata.AuthorEmail ?? app.AuthorEmail;
        app.AuthorWebSite = metadata.AuthorWebSite ?? app.AuthorWebSite;
        app.AuthorPhone = metadata.AuthorPhone ?? app.AuthorPhone;
        app.PreferredSigner = metadata.PreferredSigner ?? app.PreferredSigner;
        app.Bitcoin = metadata.Bitcoin ?? app.Bitcoin;
        app.Litecoin = metadata.Litecoin ?? app.Litecoin;
        app.Liberapay = metadata.Liberapay ?? app.Liberapay;
        app.OpenCollective = metadata.OpenCollective ?? app.OpenCollective;
        app.DonateJson = JsonValue.SerializeList(metadata.Donate);
        app.Added = metadata.Added > 0 ? metadata.Added : app.Added;
        app.LastUpdated = metadata.LastUpdated > 0 ? metadata.LastUpdated : app.LastUpdated;
        app.ImportSourceId ??= source.Id;
        app.UpdatedAt = DateTimeOffset.UtcNow;

        var categories = metadata.Categories ?? [];
        app.CategoriesJson = JsonValue.SerializeList(categories);
        app.CategoryLinks.Clear();
        foreach (var category in categories.Distinct(StringComparer.Ordinal))
        {
            app.CategoryLinks.Add(new AppCategory { AppId = app.Id, CategoryKey = category });
        }

        if (app.IconBlobId is null)
        {
            var icon = metadata.Icon?.Values.FirstOrDefault();
            if (icon is not null)
            {
                var iconBytes = await remote.DownloadAsync($"{repo.BaseUrl}/{icon.Name.TrimStart('/')}", 10 * 1024 * 1024, cancellationToken);
                var blob = await blobs.SaveBytesAsync(iconBytes, Path.GetFileName(icon.Name), ContentType(icon.Name), cancellationToken);
                app.IconBlobId = blob.Sha256;
            }
        }

        if (app.FeatureGraphicBlobId is null && metadata.FeatureGraphic is { Count: > 0 })
        {
            var graphic = metadata.FeatureGraphic.Values.First();
            var bytes = await remote.DownloadAsync($"{repo.BaseUrl}/{graphic.Name.TrimStart('/')}", 20 * 1024 * 1024, cancellationToken);
            var blob = await blobs.SaveBytesAsync(bytes, Path.GetFileName(graphic.Name), ContentType(graphic.Name), cancellationToken);
            app.FeatureGraphicBlobId = blob.Sha256;
        }

        if (app.Screenshots.Count == 0 && metadata.Screenshots is not null)
        {
            await AddScreenshotsAsync(app, metadata.Screenshots, repo, cancellationToken);
        }
    }

    private async Task AddScreenshotsAsync(App app, ScreenshotsV2 screenshots, RemoteRepo repo, CancellationToken cancellationToken)
    {
        foreach (var (formFactor, localized) in EnumerateScreenshots(screenshots))
        {
            foreach (var (locale, files) in localized)
            {
                var index = 1;
                foreach (var file in files)
                {
                    var bytes = await remote.DownloadAsync($"{repo.BaseUrl}/{file.Name.TrimStart('/')}", 20 * 1024 * 1024, cancellationToken);
                    var blob = await blobs.SaveBytesAsync(bytes, Path.GetFileName(file.Name), ContentType(file.Name), cancellationToken);
                    app.Screenshots.Add(new AppScreenshot
                    {
                        AppId = app.Id,
                        FormFactor = formFactor,
                        Locale = locale,
                        SortOrder = index++,
                        BlobId = blob.Sha256,
                    });
                }
            }
        }
    }

    private static IEnumerable<(string FormFactor, Dictionary<string, List<FileV2>> Localized)> EnumerateScreenshots(ScreenshotsV2 screenshots)
    {
        if (screenshots.Phone is not null) yield return ("phone", screenshots.Phone);
        if (screenshots.SevenInch is not null) yield return ("sevenInch", screenshots.SevenInch);
        if (screenshots.TenInch is not null) yield return ("tenInch", screenshots.TenInch);
        if (screenshots.Wear is not null) yield return ("wear", screenshots.Wear);
        if (screenshots.Tv is not null) yield return ("tv", screenshots.Tv);
    }

    private static string SerializeAntiFeatures(Dictionary<string, Dictionary<string, string>>? antiFeatures)
    {
        if (antiFeatures is null || antiFeatures.Count == 0)
        {
            return "{}";
        }

        var values = antiFeatures.ToDictionary(
            x => x.Key,
            x => x.Value.Values.FirstOrDefault() ?? string.Empty,
            StringComparer.Ordinal);
        return JsonValue.SerializeMap(values);
    }

    private static string ContentType(string path)
    {
        if (path.EndsWith(".webp", StringComparison.OrdinalIgnoreCase)) return "image/webp";
        if (path.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase)) return "image/jpeg";
        return "image/png";
    }
}
