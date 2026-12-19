using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Netfds.Core.Abstractions;
using Netfds.Core.Configuration;
using Netfds.Core.Domain;
using Netfds.Core.Fdroid;
using Netfds.Core.Models;
using Netfds.Infrastructure.Data;

namespace Netfds.Infrastructure.Publishing;

public sealed class IndexV2Builder(
    NetfdsDbContext db,
    IOptions<NetfdsOptions> netfdsOptions) : IIndexV2Builder
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        WriteIndented = false,
    };

    public async Task<IndexBuildResult> BuildAsync(
        Guid repositoryId,
        string outputDirectory,
        long timestamp,
        CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(outputDirectory);
        var options = netfdsOptions.Value;
        var repository = await db.Repositories
            .AsNoTracking()
            .Include(x => x.IconBlob)
            .Include(x => x.Mirrors)
            .Include(x => x.Categories)
            .Include(x => x.AntiFeatures)
            .Include(x => x.ReleaseChannels)
            .SingleOrDefaultAsync(x => x.Id == repositoryId, cancellationToken)
            ?? throw new InvalidOperationException($"Repository {repositoryId} was not found.");

        var apps = await db.Apps
            .AsNoTracking()
            .Where(x => x.RepositoryId == repositoryId && x.IsPublished && !x.IsArchived)
            .Include(x => x.Versions.Where(v => v.IsPublished))
            .Include(x => x.Screenshots)
            .Include(x => x.CategoryLinks)
            .OrderBy(x => x.PackageName)
            .ToListAsync(cancellationToken);

        var blobIds = new HashSet<string>(StringComparer.Ordinal);
        AddBlobId(blobIds, repository.IconBlobId);
        foreach (var app in apps)
        {
            AddBlobId(blobIds, app.IconBlobId);
            AddBlobId(blobIds, app.FeatureGraphicBlobId);
            AddBlobId(blobIds, app.PromoGraphicBlobId);
            AddBlobId(blobIds, app.TvBannerBlobId);
            foreach (var screenshot in app.Screenshots)
            {
                AddBlobId(blobIds, screenshot.BlobId);
            }

            foreach (var version in app.Versions)
            {
                AddBlobId(blobIds, version.ApkBlobId);
            }
        }

        var blobs = await db.Blobs
            .AsNoTracking()
            .Where(x => blobIds.Contains(x.Sha256))
            .ToDictionaryAsync(x => x.Sha256, StringComparer.Ordinal, cancellationToken);

        var files = new List<RepoFilePlan>();
        var usedCategories = new HashSet<string>(StringComparer.Ordinal);
        var usedAntiFeatures = new HashSet<string>(StringComparer.Ordinal);
        var usedChannels = new HashSet<string>(StringComparer.Ordinal);

        var index = new IndexV2
        {
            Repo = new RepoV2
            {
                Name = LocalizedOrFallback(repository.NameJson, repository.DefaultName, options.DefaultLocale),
                Description = LocalizedOrFallback(repository.DescriptionJson, null, options.DefaultLocale),
                Address = repository.Address ?? BuildAddress(repository, options),
                WebBaseUrl = repository.WebBaseUrl ?? options.PublicBaseUrl.TrimEnd('/'),
                Timestamp = timestamp,
                Mirrors = repository.Mirrors.Count == 0
                    ? null
                    : repository.Mirrors.Select(x => new MirrorV2
                    {
                        Url = x.Url,
                        CountryCode = x.CountryCode,
                        DnsA = JsonValue.DeserializeList(x.DnsAJson),
                        DnsAAAA = JsonValue.DeserializeList(x.DnsAaaaJson),
                    }).ToList(),
            },
        };

        if (repository.IconBlob is not null)
        {
            var target = $"/icons/repo-{repository.IconBlob.Sha256[..8]}{Extension(repository.IconBlob)}";
            index.Repo.Icon = new Dictionary<string, FileV2>
            {
                [options.DefaultLocale] = ToFileV2(repository.IconBlob, target),
            };
            files.Add(new RepoFilePlan(repository.IconBlob.Sha256, target.TrimStart('/'), repository.IconBlob.ContentType));
        }

        foreach (var app in apps)
        {
            foreach (var category in app.CategoryLinks.Select(x => x.CategoryKey))
            {
                usedCategories.Add(category);
            }

            foreach (var version in app.Versions)
            {
                foreach (var antiFeature in DeserializeMap(version.AntiFeaturesJson).Keys)
                {
                    usedAntiFeatures.Add(antiFeature);
                }

                foreach (var channel in JsonValue.DeserializeList(version.ReleaseChannelsJson))
                {
                    usedChannels.Add(ReleaseChannelKeys.Canonicalize(channel));
                }
            }

            var package = BuildPackage(app, blobs, files, options.DefaultLocale);
            index.Packages[app.PackageName] = package;
        }

        index.Repo.Categories = BuildCategories(repository, usedCategories, options.DefaultLocale);
        index.Repo.AntiFeatures = BuildAntiFeatures(repository, usedAntiFeatures, options.DefaultLocale);
        index.Repo.ReleaseChannels = BuildChannels(repository, usedChannels, options.DefaultLocale);

        var indexPath = Path.Combine(outputDirectory, "index-v2.json");
        await using (var stream = new FileStream(indexPath, FileMode.Create, FileAccess.Write, FileShare.None, 128 * 1024, useAsync: true))
        {
            await JsonSerializer.SerializeAsync(stream, index, JsonOptions, cancellationToken);
        }

        var indexSha = await ComputeSha256Async(indexPath, cancellationToken);
        var indexSize = new FileInfo(indexPath).Length;
        var numPackages = index.Packages.Count;

        var entry = new Entry
        {
            Timestamp = timestamp,
            Version = repository.IndexVersion,
            MaxAge = repository.MaxAge,
            Index = new EntryFileV2
            {
                Name = "/index-v2.json",
                Sha256 = indexSha,
                Size = indexSize,
                NumPackages = numPackages,
            },
            Diffs = [],
        };

        var entryPath = Path.Combine(outputDirectory, "entry.json");
        await File.WriteAllTextAsync(entryPath, JsonSerializer.Serialize(entry, JsonOptions), cancellationToken);
        var entryBytes = await File.ReadAllBytesAsync(entryPath, cancellationToken);
        var entrySha = Convert.ToHexStringLower(SHA256.HashData(entryBytes));

        return new IndexBuildResult(
            timestamp,
            indexPath,
            indexSha,
            indexSize,
            numPackages,
            entryPath,
            JsonSerializer.Serialize(entry, JsonOptions),
            entrySha,
            entryBytes.Length,
            files);
    }

    private PackageV2 BuildPackage(
        App app,
        IReadOnlyDictionary<string, Blob> blobs,
        List<RepoFilePlan> files,
        string defaultLocale)
    {
        var metadata = new MetadataV2
        {
            Added = app.Added,
            LastUpdated = app.LastUpdated,
            Name = LocalizedOrFallback(app.NameJson, app.DefaultName, defaultLocale),
            Summary = LocalizedOrFallback(app.SummaryJson, null, defaultLocale),
            Description = LocalizedOrFallback(app.DescriptionJson, null, defaultLocale),
            License = NullIfEmpty(app.License),
            SourceCode = NullIfEmpty(app.SourceCode),
            IssueTracker = NullIfEmpty(app.IssueTracker),
            Changelog = NullIfEmpty(app.Changelog),
            WebSite = NullIfEmpty(app.WebSite),
            Translation = NullIfEmpty(app.Translation),
            AuthorName = NullIfEmpty(app.AuthorName),
            AuthorEmail = NullIfEmpty(app.AuthorEmail),
            AuthorWebSite = NullIfEmpty(app.AuthorWebSite),
            AuthorPhone = NullIfEmpty(app.AuthorPhone),
            Bitcoin = NullIfEmpty(app.Bitcoin),
            Litecoin = NullIfEmpty(app.Litecoin),
            Liberapay = NullIfEmpty(app.Liberapay),
            OpenCollective = NullIfEmpty(app.OpenCollective),
            FlattrId = NullIfEmpty(app.Flattr),
            Categories = app.CategoryLinks.Select(x => x.CategoryKey).OrderBy(x => x, StringComparer.Ordinal).ToList(),
            PreferredSigner = NullIfEmpty(app.PreferredSigner),
            Donate = JsonValue.DeserializeList(app.DonateJson),
            Video = LocalizedOrFallback(app.VideoJson, null, defaultLocale),
        };

        if (metadata.Categories.Count == 0)
        {
            metadata.Categories = JsonValue.DeserializeList(app.CategoriesJson);
        }

        if (app.IconBlobId is not null && blobs.TryGetValue(app.IconBlobId, out var icon))
        {
            var target = $"/{app.PackageName}/{defaultLocale}/icon_{icon.Sha256[..8]}{Extension(icon)}";
            metadata.Icon = new Dictionary<string, FileV2> { [defaultLocale] = ToFileV2(icon, target) };
            files.Add(new RepoFilePlan(icon.Sha256, target.TrimStart('/'), icon.ContentType));
        }

        AddGraphic(app.FeatureGraphicBlobId, "featureGraphic", app.PackageName, defaultLocale, metadata, blobs, files);
        AddGraphic(app.PromoGraphicBlobId, "promoGraphic", app.PackageName, defaultLocale, metadata, blobs, files);
        AddGraphic(app.TvBannerBlobId, "tvBanner", app.PackageName, defaultLocale, metadata, blobs, files);

        if (app.Screenshots.Count > 0)
        {
            metadata.Screenshots = BuildScreenshots(app, blobs, files, defaultLocale);
        }

        var versionCodeCounts = app.Versions
            .GroupBy(x => x.VersionCode)
            .ToDictionary(x => x.Key, x => x.Count());

        var versions = new Dictionary<string, PackageVersionV2>(StringComparer.Ordinal);
        foreach (var version in app.Versions.OrderBy(x => x.VersionCode))
        {
            var suffix = versionCodeCounts[version.VersionCode] > 1 ? $"-{version.Sha256[..8]}" : string.Empty;
            var apkTarget = $"/{app.PackageName}-{version.VersionCode}{suffix}.apk";
            var manifest = new ManifestV2
            {
                VersionName = version.VersionName,
                VersionCode = version.VersionCode,
                UsesSdk = version.MinSdk is not null && version.TargetSdk is not null
                    ? new UsesSdkV2 { MinSdkVersion = version.MinSdk.Value, TargetSdkVersion = version.TargetSdk.Value }
                    : null,
                MaxSdkVersion = version.MaxSdk,
                Signer = JsonValue.DeserializeList(version.SignerSha256Json) is { Count: > 0 } signers
                    ? new SignerV2
                    {
                        Sha256 = signers,
                        HasMultipleSigners = version.HasMultipleSigners,
                    }
                    : null,
                UsesPermission = DeserializePermissions(version.PermissionsJson),
                UsesPermissionSdk23 = DeserializePermissions(version.PermissionsSdk23Json),
                NativeCode = JsonValue.DeserializeList(version.NativeCodesJson),
                Features = JsonValue.DeserializeList(version.FeaturesJson)
                    .Select(x => new FeatureV2 { Name = x })
                    .ToList(),
            };

            versions[version.Sha256] = new PackageVersionV2
            {
                Added = version.Added,
                File = new FileV1
                {
                    Name = apkTarget,
                    Sha256 = version.Sha256,
                    Size = version.Size,
                },
                Manifest = manifest,
                ReleaseChannels = ReleaseChannelKeys.Canonicalize(JsonValue.DeserializeList(version.ReleaseChannelsJson)),
                AntiFeatures = ToLocalizedMap(version.AntiFeaturesJson, defaultLocale),
                WhatsNew = LocalizedOrFallback(version.WhatsNewJson, null, defaultLocale),
            };

            if (version.ApkBlobId is not null && blobs.TryGetValue(version.ApkBlobId, out var apk))
            {
                files.Add(new RepoFilePlan(apk.Sha256, apkTarget.TrimStart('/'), apk.ContentType));
            }
        }

        if (metadata.PreferredSigner is null && app.Versions.Count > 0)
        {
            metadata.PreferredSigner = JsonValue.DeserializeList(app.Versions.OrderByDescending(x => x.VersionCode).First().SignerSha256Json).FirstOrDefault();
        }

        return new PackageV2 { Metadata = metadata, Versions = versions };
    }

    private static ScreenshotsV2? BuildScreenshots(
        App app,
        IReadOnlyDictionary<string, Blob> blobs,
        List<RepoFilePlan> files,
        string defaultLocale)
    {
        var result = new ScreenshotsV2();
        var any = false;

        foreach (var formFactor in new[] { "phone", "sevenInch", "tenInch", "wear", "tv" })
        {
            var grouped = app.Screenshots
                .Where(x => x.FormFactor.Equals(formFactor, StringComparison.OrdinalIgnoreCase))
                .OrderBy(x => x.SortOrder)
                .ToList();
            if (grouped.Count == 0)
            {
                continue;
            }

            var localeMap = new Dictionary<string, List<FileV2>>(StringComparer.OrdinalIgnoreCase);
            var index = 1;
            foreach (var screenshot in grouped)
            {
                if (!blobs.TryGetValue(screenshot.BlobId, out var blob))
                {
                    continue;
                }

                var locale = string.IsNullOrWhiteSpace(screenshot.Locale) ? defaultLocale : screenshot.Locale;
                var target = $"/{app.PackageName}/{locale}/{formFactor}Screenshots/{index}{Extension(blob)}";
                if (!localeMap.TryGetValue(locale, out var list))
                {
                    list = [];
                    localeMap[locale] = list;
                }

                list.Add(ToFileV2(blob, target));
                files.Add(new RepoFilePlan(blob.Sha256, target.TrimStart('/'), blob.ContentType));
                index++;
            }

            if (localeMap.Count == 0)
            {
                continue;
            }

            any = true;
            switch (formFactor)
            {
                case "phone":
                    result.Phone = localeMap;
                    break;
                case "sevenInch":
                    result.SevenInch = localeMap;
                    break;
                case "tenInch":
                    result.TenInch = localeMap;
                    break;
                case "wear":
                    result.Wear = localeMap;
                    break;
                case "tv":
                    result.Tv = localeMap;
                    break;
            }
        }

        return any ? result : null;
    }

    private static void AddGraphic(
        string? blobId,
        string kind,
        string packageName,
        string defaultLocale,
        MetadataV2 metadata,
        IReadOnlyDictionary<string, Blob> blobs,
        List<RepoFilePlan> files)
    {
        if (blobId is null || !blobs.TryGetValue(blobId, out var blob))
        {
            return;
        }

        var target = $"/{packageName}/{defaultLocale}/{kind}_{blob.Sha256[..8]}{Extension(blob)}";
        var file = new Dictionary<string, FileV2> { [defaultLocale] = ToFileV2(blob, target) };
        switch (kind)
        {
            case "featureGraphic":
                metadata.FeatureGraphic = file;
                break;
            case "promoGraphic":
                metadata.PromoGraphic = file;
                break;
            case "tvBanner":
                metadata.TvBanner = file;
                break;
        }

        files.Add(new RepoFilePlan(blob.Sha256, target.TrimStart('/'), blob.ContentType));
    }

    private static Dictionary<string, CategoryV2>? BuildCategories(
        Repository repository,
        HashSet<string> used,
        string defaultLocale)
    {
        var result = new Dictionary<string, CategoryV2>(StringComparer.Ordinal);
        foreach (var category in repository.Categories.OrderBy(x => x.SortOrder).ThenBy(x => x.Key, StringComparer.Ordinal))
        {
            var name = LocalizedOrFallback(category.NameJson, category.Key, defaultLocale) ?? new Dictionary<string, string> { [defaultLocale] = category.Key };
            result[category.Key] = new CategoryV2
            {
                Name = name,
                Description = LocalizedOrFallback(category.DescriptionJson, null, defaultLocale),
            };
        }

        foreach (var category in used)
        {
            if (!result.ContainsKey(category))
            {
                result[category] = new CategoryV2 { Name = new Dictionary<string, string> { [defaultLocale] = category } };
            }
        }

        return result.Count == 0 ? null : result;
    }

    private static Dictionary<string, AntiFeatureV2>? BuildAntiFeatures(
        Repository repository,
        HashSet<string> used,
        string defaultLocale)
    {
        var result = new Dictionary<string, AntiFeatureV2>(StringComparer.Ordinal);
        foreach (var antiFeature in repository.AntiFeatures)
        {
            result[antiFeature.Key] = new AntiFeatureV2
            {
                Name = LocalizedOrFallback(antiFeature.NameJson, antiFeature.Key, defaultLocale) ??
                       new Dictionary<string, string> { [defaultLocale] = antiFeature.Key },
                Description = LocalizedOrFallback(antiFeature.DescriptionJson, null, defaultLocale),
            };
        }

        foreach (var antiFeature in used)
        {
            if (!result.ContainsKey(antiFeature))
            {
                result[antiFeature] = new AntiFeatureV2
                {
                    Name = new Dictionary<string, string> { [defaultLocale] = antiFeature },
                };
            }
        }

        return result.Count == 0 ? null : result;
    }

    private static Dictionary<string, ReleaseChannelV2>? BuildChannels(
        Repository repository,
        HashSet<string> used,
        string defaultLocale)
    {
        var result = new Dictionary<string, ReleaseChannelV2>(StringComparer.Ordinal);
        foreach (var channel in repository.ReleaseChannels.OrderBy(x => x.Key == ReleaseChannelKeys.Beta ? 0 : 1))
        {
            var key = ReleaseChannelKeys.Canonicalize(channel.Key);
            if (result.ContainsKey(key))
            {
                continue;
            }

            result[key] = new ReleaseChannelV2
            {
                Name = LocalizedOrFallback(channel.NameJson, key, defaultLocale) ??
                       new Dictionary<string, string> { [defaultLocale] = key },
                Description = LocalizedOrFallback(channel.DescriptionJson, null, defaultLocale),
            };
        }

        foreach (var channel in used)
        {
            if (!result.ContainsKey(channel))
            {
                result[channel] = new ReleaseChannelV2
                {
                    Name = new Dictionary<string, string> { [defaultLocale] = channel },
                };
            }
        }

        return result.Count == 0 ? null : result;
    }

    private static List<PermissionV2>? DeserializePermissions(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            var permissions = JsonSerializer.Deserialize<List<PermissionV2>>(json, JsonOptions);
            return permissions is { Count: > 0 } ? permissions : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static Dictionary<string, Dictionary<string, string>>? ToLocalizedMap(string? json, string defaultLocale)
    {
        var values = DeserializeMap(json);
        return values.Count == 0
            ? null
            : values.ToDictionary(x => x.Key, x => new Dictionary<string, string> { [defaultLocale] = x.Value }, StringComparer.Ordinal);
    }

    private static Dictionary<string, string> DeserializeMap(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            var raw = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json, JsonOptions);
            if (raw is null)
            {
                return [];
            }

            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var (key, value) in raw)
            {
                if (value.ValueKind == JsonValueKind.String)
                {
                    result[key] = value.GetString() ?? string.Empty;
                }
                else if (value.ValueKind == JsonValueKind.Object)
                {
                    var localized = value.Deserialize<Dictionary<string, string>>(JsonOptions);
                    result[key] = localized?.Values.FirstOrDefault() ?? string.Empty;
                }
            }

            return result;
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static Dictionary<string, string>? LocalizedOrFallback(string? json, string? fallback, string defaultLocale)
    {
        var values = LocalizedText.Deserialize(json);
        if (values.Count == 0 && !string.IsNullOrWhiteSpace(fallback))
        {
            values[defaultLocale] = fallback;
        }

        return values.Count == 0 ? null : values;
    }

    private static FileV2 ToFileV2(Blob blob, string target)
    {
        return new FileV2
        {
            Name = target,
            Sha256 = blob.Sha256,
            Size = blob.Size,
        };
    }

    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;

    private static void AddBlobId(ISet<string> ids, string? id)
    {
        if (!string.IsNullOrWhiteSpace(id))
        {
            ids.Add(id);
        }
    }

    private static string BuildAddress(Repository repository, NetfdsOptions options)
    {
        var prefix = options.RepoPathPrefix.TrimEnd('/');
        var baseUrl = options.PublicBaseUrl.TrimEnd('/');
        if (repository.IsDefault || repository.Slug.Equals(options.DefaultRepoSlug, StringComparison.OrdinalIgnoreCase))
        {
            return $"{baseUrl}{prefix}/repo";
        }

        return $"{baseUrl}{prefix}/{repository.Slug}/repo";
    }

    private static string Extension(Blob blob)
    {
        var extension = Path.GetExtension(blob.OriginalFileName ?? string.Empty);
        if (!string.IsNullOrWhiteSpace(extension) && extension.Length <= 10)
        {
            return extension.ToLowerInvariant();
        }

        return blob.ContentType switch
        {
            "image/png" => ".png",
            "image/webp" => ".webp",
            "image/jpeg" => ".jpg",
            "application/vnd.android.package-archive" => ".apk",
            _ => string.Empty,
        };
    }

    private static async Task<string> ComputeSha256Async(string path, CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024, useAsync: true);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[128 * 1024];
        int read;
        while ((read = await stream.ReadAsync(buffer, cancellationToken)) > 0)
        {
            hash.AppendData(buffer, 0, read);
        }

        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }
}


