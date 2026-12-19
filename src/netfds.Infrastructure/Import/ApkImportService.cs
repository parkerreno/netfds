using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Netfds.Core.Abstractions;
using Netfds.Core.Configuration;
using Netfds.Core.Domain;
using Netfds.Core.Fdroid;
using Netfds.Infrastructure.Data;

namespace Netfds.Infrastructure.Import;

public sealed class ApkImportService(
    NetfdsDbContext db,
    IBlobService blobs,
    IApkInspector inspector,
    IRepositoryPublisher publisher,
    IOptions<NetfdsOptions> netfdsOptions) : IApkImportService
{
    public async Task<ApkImportResult> ImportAsync(
        Guid repositoryId,
        Stream apk,
        string fileName,
        bool publishImmediately = false,
        string? sourceUrl = null,
        IReadOnlyList<string>? releaseChannels = null,
        CancellationToken cancellationToken = default)
    {
        var repository = await db.Repositories.SingleOrDefaultAsync(x => x.Id == repositoryId, cancellationToken)
            ?? throw new InvalidOperationException($"Repository {repositoryId} was not found.");

        var blob = await blobs.SaveAsync(apk, fileName, "application/vnd.android.package-archive", cancellationToken);
        await using var content = await blobs.OpenReadAsync(blob.Sha256, cancellationToken) ?? throw new InvalidOperationException("Saved APK blob could not be opened.");
        var inspection = await inspector.InspectAsync(content, cancellationToken);

        var packageNormalized = inspection.PackageName.ToLowerInvariant();
        var app = await db.Apps
            .Include(x => x.Versions)
            .SingleOrDefaultAsync(x => x.RepositoryId == repositoryId && x.PackageNameNormalized == packageNormalized, cancellationToken);

        var warnings = inspection.Warnings.ToList();
        var appCreated = false;
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var locale = netfdsOptions.Value.DefaultLocale;

        if (app is null)
        {
            appCreated = true;
            app = new App
            {
                RepositoryId = repositoryId,
                PackageName = inspection.PackageName,
                PackageNameNormalized = packageNormalized,
                DefaultName = string.IsNullOrWhiteSpace(inspection.Label) ? inspection.PackageName : inspection.Label!,
                NameJson = LocalizedText.ToJson(locale, string.IsNullOrWhiteSpace(inspection.Label) ? inspection.PackageName : inspection.Label!),
                SummaryJson = "{}",
                DescriptionJson = "{}",
                Added = now,
                LastUpdated = now,
                PreferredSigner = inspection.SignerSha256.FirstOrDefault(),
                IsPublished = false,
                CreatedAt = DateTimeOffset.UtcNow,
                UpdatedAt = DateTimeOffset.UtcNow,
            };
            db.Apps.Add(app);
        }

        if (app.IconBlobId is null && inspection.IconBytes is { Length: > 0 } iconBytes)
        {
            var iconBlob = await blobs.SaveBytesAsync(
                iconBytes,
                $"{inspection.PackageName}.png",
                inspection.IconContentType ?? "image/png",
                cancellationToken);
            app.IconBlobId = iconBlob.Sha256;
        }

        var existing = app.Versions.FirstOrDefault(x =>
            x.VersionCode == inspection.VersionCode &&
            string.Equals(x.Sha256, blob.Sha256, StringComparison.OrdinalIgnoreCase));
        if (existing is not null)
        {
            await db.SaveChangesAsync(cancellationToken);
            return new ApkImportResult(app.Id, existing.Id, app.PackageName, existing.VersionCode, appCreated, false, warnings);
        }

        var preferredSigner = app.PreferredSigner;
        if (!string.IsNullOrWhiteSpace(preferredSigner) &&
            inspection.SignerSha256.Count > 0 &&
            !inspection.SignerSha256.Contains(preferredSigner, StringComparer.OrdinalIgnoreCase))
        {
            warnings.Add($"Signer changed: expected {preferredSigner}, got {string.Join(", ", inspection.SignerSha256)}.");
        }

        var version = new AppVersion
        {
            AppId = app.Id,
            VersionCode = inspection.VersionCode,
            VersionName = inspection.VersionName,
            ApkBlobId = blob.Sha256,
            FileName = $"{app.PackageName}-{inspection.VersionCode}.apk",
            Sha256 = blob.Sha256,
            Size = blob.Size,
            Added = now,
            MinSdk = inspection.MinSdk,
            TargetSdk = inspection.TargetSdk,
            MaxSdk = inspection.MaxSdk,
            NativeCodesJson = JsonValue.SerializeList(inspection.NativeCodes),
            SignerSha256Json = JsonValue.SerializeList(inspection.SignerSha256),
            HasMultipleSigners = inspection.HasMultipleSigners,
            PermissionsJson = JsonSerializer.Serialize(
                inspection.Permissions.Select(x => new PermissionV2 { Name = x.Name, MaxSdkVersion = x.MaxSdkVersion }),
                LocalizedText.JsonOptions),
            PermissionsSdk23Json = JsonSerializer.Serialize(
                inspection.PermissionsSdk23.Select(x => new PermissionV2 { Name = x.Name, MaxSdkVersion = x.MaxSdkVersion }),
                LocalizedText.JsonOptions),
            FeaturesJson = JsonValue.SerializeList(inspection.Features),
            ReleaseChannelsJson = JsonValue.SerializeList(releaseChannels),
            WhatsNewJson = "{}",
            AntiFeaturesJson = "{}",
            SourceUrl = sourceUrl,
            IsDraft = true,
            IsPublished = false,
            VerificationStatus = "Parsed",
            CreatedAt = DateTimeOffset.UtcNow,
        };
        db.AppVersions.Add(version);

        if (string.IsNullOrWhiteSpace(app.PreferredSigner))
        {
            app.PreferredSigner = inspection.SignerSha256.FirstOrDefault();
        }

        app.LastUpdated = now;
        app.UpdatedAt = DateTimeOffset.UtcNow;

        if (publishImmediately)
        {
            version.IsDraft = false;
            version.IsPublished = true;
            app.IsPublished = true;
        }

        await db.SaveChangesAsync(cancellationToken);

        if (publishImmediately)
        {
            await publisher.PublishAsync(repositoryId, "apk-import", cancellationToken);
        }

        return new ApkImportResult(app.Id, version.Id, app.PackageName, version.VersionCode, appCreated, true, warnings);
    }
}
