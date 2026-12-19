using System.ComponentModel.DataAnnotations;

namespace Netfds.Core.Domain;

public enum ImportSourceType
{
    [Display(Name = "GitHub releases")]
    GitHubRelease = 1,

    [Display(Name = "F-Droid mirror")]
    MirrorRepo = 2,
}

public enum JobStatus
{
    Pending = 0,
    Running = 1,
    Succeeded = 2,
    Failed = 3,
    Dead = 4,
    CompletedWithWarnings = 5,
}

public enum RepositoryPublishState
{
    Idle = 0,
    Pending = 1,
    Publishing = 2,
    Failed = 3,
}

public sealed class Repository
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public string Slug { get; set; } = string.Empty;
    public string SlugNormalized { get; set; } = string.Empty;
    public string DefaultName { get; set; } = string.Empty;
    public string NameJson { get; set; } = "{}";
    public string DescriptionJson { get; set; } = "{}";
    public string? Address { get; set; }
    public string? WebBaseUrl { get; set; }
    public string? IconBlobId { get; set; }
    public Blob? IconBlob { get; set; }
    public long Timestamp { get; set; }
    public int IndexVersion { get; set; } = 20002;
    public int? MaxAge { get; set; }
    public bool IsDefault { get; set; }
    public bool IsEnabled { get; set; } = true;
    public int KeepVersions { get; set; }
    public RepositoryPublishState PublishState { get; set; } = RepositoryPublishState.Idle;
    public DateTimeOffset? LastPublishedAt { get; set; }
    public string ConcurrencyStamp { get; set; } = Guid.NewGuid().ToString("N");
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public List<RepositoryMirror> Mirrors { get; set; } = [];
    public List<RepositoryCategory> Categories { get; set; } = [];
    public List<RepositoryAntiFeature> AntiFeatures { get; set; } = [];
    public List<RepositoryReleaseChannel> ReleaseChannels { get; set; } = [];
    public List<App> Apps { get; set; } = [];
}

public sealed class RepositoryMirror
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid RepositoryId { get; set; }
    public Repository? Repository { get; set; }
    public string Url { get; set; } = string.Empty;
    public string? CountryCode { get; set; }
    public string? DnsAJson { get; set; }
    public string? DnsAaaaJson { get; set; }
}

public sealed class RepositoryCategory
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid RepositoryId { get; set; }
    public Repository? Repository { get; set; }
    public string Key { get; set; } = string.Empty;
    public string NameJson { get; set; } = "{}";
    public string DescriptionJson { get; set; } = "{}";
    public string? IconBlobId { get; set; }
    public int SortOrder { get; set; }
}

public sealed class RepositoryAntiFeature
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid RepositoryId { get; set; }
    public Repository? Repository { get; set; }
    public string Key { get; set; } = string.Empty;
    public string NameJson { get; set; } = "{}";
    public string DescriptionJson { get; set; } = "{}";
    public string? IconBlobId { get; set; }
}

public sealed class RepositoryReleaseChannel
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid RepositoryId { get; set; }
    public Repository? Repository { get; set; }
    public string Key { get; set; } = string.Empty;
    public string NameJson { get; set; } = "{}";
    public string DescriptionJson { get; set; } = "{}";
}

public sealed class SigningKey
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid RepositoryId { get; set; }
    public Repository? Repository { get; set; }
    public string Alias { get; set; } = "netfds";
    public string Subject { get; set; } = string.Empty;
    public string CertificateSha256 { get; set; } = string.Empty;
    public byte[] EncryptedPfx { get; set; } = [];
    public string ProtectedPfxPassword { get; set; } = string.Empty;
    public string Algorithm { get; set; } = "RSA";
    public int KeySize { get; set; } = 3072;
    public bool IsActive { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class Blob
{
    public string Sha256 { get; set; } = string.Empty;
    public long Size { get; set; }
    public string RelativePath { get; set; } = string.Empty;
    public string ContentType { get; set; } = "application/octet-stream";
    public string? OriginalFileName { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class App
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid RepositoryId { get; set; }
    public Repository? Repository { get; set; }
    public string PackageName { get; set; } = string.Empty;
    public string PackageNameNormalized { get; set; } = string.Empty;
    public string DefaultName { get; set; } = string.Empty;
    public string NameJson { get; set; } = "{}";
    public string SummaryJson { get; set; } = "{}";
    public string DescriptionJson { get; set; } = "{}";
    public long Added { get; set; }
    public long LastUpdated { get; set; }
    public string? License { get; set; }
    public string? SourceCode { get; set; }
    public string? IssueTracker { get; set; }
    public string? Changelog { get; set; }
    public string? WebSite { get; set; }
    public string? Translation { get; set; }
    public string? VideoJson { get; set; }
    public string? AuthorName { get; set; }
    public string? AuthorEmail { get; set; }
    public string? AuthorWebSite { get; set; }
    public string? AuthorPhone { get; set; }
    public string? DonateJson { get; set; }
    public string? Bitcoin { get; set; }
    public string? Litecoin { get; set; }
    public string? Liberapay { get; set; }
    public string? OpenCollective { get; set; }
    public string? Flattr { get; set; }
    public string? PreferredSigner { get; set; }
    public string CategoriesJson { get; set; } = "[]";
    public string AntiFeaturesJson { get; set; } = "{}";
    public string ReleaseChannelsJson { get; set; } = "[]";
    public string? IconBlobId { get; set; }
    public string? FeatureGraphicBlobId { get; set; }
    public string? PromoGraphicBlobId { get; set; }
    public string? TvBannerBlobId { get; set; }
    public bool IsPublished { get; set; }
    public bool IsArchived { get; set; }
    public Guid? ImportSourceId { get; set; }
    public ImportSource? ImportSource { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; set; } = DateTimeOffset.UtcNow;

    public List<AppVersion> Versions { get; set; } = [];
    public List<AppScreenshot> Screenshots { get; set; } = [];
    public List<AppCategory> CategoryLinks { get; set; } = [];
}

public sealed class AppCategory
{
    public Guid AppId { get; set; }
    public App? App { get; set; }
    public string CategoryKey { get; set; } = string.Empty;
}

public sealed class AppScreenshot
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid AppId { get; set; }
    public App? App { get; set; }
    public string FormFactor { get; set; } = "phone";
    public string Locale { get; set; } = "en-US";
    public int SortOrder { get; set; }
    public string BlobId { get; set; } = string.Empty;
    public Blob? Blob { get; set; }
}

public sealed class AppVersion
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid AppId { get; set; }
    public App? App { get; set; }
    public long VersionCode { get; set; }
    public string VersionName { get; set; } = string.Empty;
    public string ApkBlobId { get; set; } = string.Empty;
    public Blob? ApkBlob { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string Sha256 { get; set; } = string.Empty;
    public long Size { get; set; }
    public long Added { get; set; }
    public int? MinSdk { get; set; }
    public int? TargetSdk { get; set; }
    public int? MaxSdk { get; set; }
    public string NativeCodesJson { get; set; } = "[]";
    public string SignerSha256Json { get; set; } = "[]";
    public bool HasMultipleSigners { get; set; }
    public string PermissionsJson { get; set; } = "[]";
    public string PermissionsSdk23Json { get; set; } = "[]";
    public string FeaturesJson { get; set; } = "[]";
    public string ReleaseChannelsJson { get; set; } = "[]";
    public string WhatsNewJson { get; set; } = "{}";
    public string AntiFeaturesJson { get; set; } = "{}";
    public string? SourceUrl { get; set; }
    public bool IsPublished { get; set; }
    public bool IsDraft { get; set; } = true;
    public string VerificationStatus { get; set; } = "Parsed";
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class RepositorySnapshot
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid RepositoryId { get; set; }
    public Repository? Repository { get; set; }
    public long Timestamp { get; set; }
    public string IndexSha256 { get; set; } = string.Empty;
    public long IndexSize { get; set; }
    public string EntrySha256 { get; set; } = string.Empty;
    public long EntrySize { get; set; }
    public int NumPackages { get; set; }
    public string? DiffFilesJson { get; set; }
    public string OutputDirectory { get; set; } = string.Empty;
    public string Status { get; set; } = "Published";
    public string? Error { get; set; }
    public DateTimeOffset PublishedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class ImportSource
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid RepositoryId { get; set; }
    public Repository? Repository { get; set; }
    public ImportSourceType Type { get; set; }
    public string Name { get; set; } = string.Empty;
    public string ConfigJson { get; set; } = "{}";
    public Guid? AppId { get; set; }
    public App? App { get; set; }
    public int IntervalMinutes { get; set; } = 360;
    public long? NextRunAtMs { get; set; }
    public DateTimeOffset? LastRunAt { get; set; }
    public string? LastETag { get; set; }
    public string? LastSeenReleaseId { get; set; }
    public bool AutoPublish { get; set; }
    public bool IsEnabled { get; set; } = true;
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
    public List<ImportSourceRun> Runs { get; set; } = [];
}

public sealed class ImportSourceRun
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid ImportSourceId { get; set; }
    public ImportSource? ImportSource { get; set; }
    public DateTimeOffset StartedAt { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? FinishedAt { get; set; }
    public JobStatus Status { get; set; } = JobStatus.Running;
    public string? Message { get; set; }
    public string? Error { get; set; }
    public int Imported { get; set; }
    public int Skipped { get; set; }
}

public sealed class BackgroundJob
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public string Type { get; set; } = string.Empty;
    public string PayloadJson { get; set; } = "{}";
    public string? CoalescingKey { get; set; }
    public int Priority { get; set; }
    public JobStatus Status { get; set; } = JobStatus.Pending;
    public int Attempts { get; set; }
    public int MaxAttempts { get; set; } = 5;
    public long RunAtMs { get; set; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    public long? LeaseUntilMs { get; set; }
    public string? LeaseOwner { get; set; }
    public string? LastError { get; set; }
    public string? Progress { get; set; }
    public long CreatedAtMs { get; set; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    public long UpdatedAtMs { get; set; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
}

public sealed class AuditEntry
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public string? ActorSubject { get; set; }
    public string? ActorEmail { get; set; }
    public string Action { get; set; } = string.Empty;
    public string? EntityType { get; set; }
    public string? EntityId { get; set; }
    public string Summary { get; set; } = string.Empty;
    public string? DataJson { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class AdminUser
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public string Subject { get; set; } = string.Empty;
    public string? Email { get; set; }
    public string? DisplayName { get; set; }
    public bool IsAdmin { get; set; } = true;
    public DateTimeOffset? LastLoginAt { get; set; }
    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;
}

public sealed class Setting
{
    public string Key { get; set; } = string.Empty;
    public string Value { get; set; } = string.Empty;
}
