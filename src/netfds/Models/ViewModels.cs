using System.ComponentModel.DataAnnotations;
using Netfds.Core.Domain;

namespace netfds.Models;

public sealed class HomeViewModel
{
    public Repository? Repository { get; init; }
    public string? Address { get; init; }
    public string? Fingerprint { get; init; }
    public IReadOnlyList<App> LatestApps { get; init; } = [];
    public IReadOnlyList<RepositoryCategory> Categories { get; init; } = [];
    public int AppCount { get; init; }
}

public sealed class AppListViewModel
{
    public Repository? Repository { get; init; }
    public IReadOnlyList<App> Apps { get; init; } = [];
    public IReadOnlyList<RepositoryCategory> Categories { get; init; } = [];
    public string? Query { get; init; }
    public string? Category { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 24;
    public int TotalCount { get; init; }
    public int TotalPages => Math.Max(1, (int)Math.Ceiling(TotalCount / (double)PageSize));
}

public sealed class AppDetailsViewModel
{
    public required Repository Repository { get; init; }
    public required App App { get; init; }
    public required IReadOnlyList<AppVersion> Versions { get; init; }
    public required IReadOnlyList<AppScreenshot> Screenshots { get; init; }
    public required string Locale { get; init; }
    public string? Address { get; init; }
    public string? Fingerprint { get; init; }
    public IReadOnlyList<string> Permissions { get; init; } = [];
    public IReadOnlyList<string> NativeCodes { get; init; } = [];
}

public sealed class AddRepoViewModel
{
    public Repository? Repository { get; init; }
    public string? Address { get; init; }
    public string? Fingerprint { get; init; }
    public string? DeepLink { get; init; }
}

public sealed class AdminDashboardViewModel
{
    public Repository? Repository { get; init; }
    public string? Address { get; init; }
    public string? Fingerprint { get; init; }
    public int AppCount { get; init; }
    public int VersionCount { get; init; }
    public int PublishedAppCount { get; init; }
    public int DraftVersionCount { get; init; }
    public int SourceCount { get; init; }
    public IReadOnlyList<App> RecentApps { get; init; } = [];
    public RepositorySnapshot? LastSnapshot { get; init; }
}

public sealed class AdminAppsViewModel
{
    public string? Query { get; init; }
    public IReadOnlyList<AdminAppRow> Apps { get; init; } = [];
}

public sealed class AdminAppRow
{
    public Guid Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public string PackageName { get; init; } = string.Empty;
    public string? IconBlobId { get; init; }
    public bool IsPublished { get; init; }
    public DateTimeOffset UpdatedAt { get; init; }
    public int VersionCount { get; init; }
    public int PublishedVersionCount { get; init; }
    public int SourceCount { get; init; }
}

public sealed class AppEditViewModel
{
    public Guid Id { get; set; }
    public Guid RepositoryId { get; set; }
    public string PackageName { get; set; } = string.Empty;
    public string? IconBlobId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string? License { get; set; }
    public string? SourceCode { get; set; }
    public string? IssueTracker { get; set; }
    public string? Changelog { get; set; }
    public string? WebSite { get; set; }
    public string? AuthorName { get; set; }
    public string? AuthorEmail { get; set; }
    public string? AuthorWebSite { get; set; }
    public string? Donate { get; set; }
    public string Categories { get; set; } = string.Empty;
    public string? PreferredSigner { get; set; }
    public bool IsPublished { get; set; }
    public IReadOnlyList<AppVersion> Versions { get; set; } = [];
    public IReadOnlyList<RepositoryCategory> AvailableCategories { get; set; } = [];
    public IReadOnlyList<ImportSource> ImportSources { get; set; } = [];
}

public sealed class LoginViewModel
{
    [Required]
    public string Username { get; set; } = string.Empty;

    [Required]
    [DataType(DataType.Password)]
    public string Password { get; set; } = string.Empty;

    public string? ReturnUrl { get; set; }
}

public sealed class UploadViewModel
{
    public bool PublishImmediately { get; set; }
}

public sealed class RepositoryEditViewModel
{
    public Guid Id { get; set; }
    public string Slug { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string? Address { get; set; }
    public string? WebBaseUrl { get; set; }
    public string? IconBlobId { get; set; }
    public string? Fingerprint { get; set; }
    public IReadOnlyList<RepositoryMirror> Mirrors { get; set; } = [];
}

public sealed class AuditViewModel
{
    public IReadOnlyList<AuditEntry> Entries { get; init; } = [];
}

public sealed class SigningViewModel
{
    public Guid RepositoryId { get; init; }
    public string RepositoryName { get; init; } = string.Empty;
    public string? Fingerprint { get; init; }
    public string? Subject { get; init; }
    public DateTimeOffset? CreatedAt { get; init; }
}

public sealed class AboutViewModel
{
    public required Microsoft.AspNetCore.Html.IHtmlContent NoticesHtml { get; init; }
    public string RepositoryUrl { get; init; } = "https://github.com/parkerreno/netfds";
    public string LicenseUrl { get; init; } = "https://github.com/parkerreno/netfds/blob/main/LICENSE";
    public string NoticesUrl { get; init; } = "https://github.com/parkerreno/netfds/blob/main/THIRD-PARTY-NOTICES.md";
}

public sealed class JobsViewModel
{
    public IReadOnlyList<AdminJobRow> Jobs { get; init; } = [];
    public Guid? SourceFilter { get; init; }
    public string? SourceFilterName { get; init; }
}

public sealed class AdminJobRow
{
    public Guid Id { get; init; }
    public string Type { get; init; } = string.Empty;
    public JobStatus Status { get; init; }
    public int Attempts { get; init; }
    public int MaxAttempts { get; init; }
    public string? Progress { get; init; }
    public string? LastError { get; init; }
    public long UpdatedAtMs { get; init; }
    public Guid? SourceId { get; init; }
    public string? SourceName { get; init; }
}

public sealed class SourcesViewModel
{
    public Repository? Repository { get; init; }
    public IReadOnlyList<AdminSourceRow> Sources { get; init; } = [];
    public Guid? AppFilter { get; init; }
    public string? AppFilterName { get; init; }
}

public sealed class AdminSourceRow
{
    public Guid Id { get; init; }
    public string Name { get; init; } = string.Empty;
    public ImportSourceType Type { get; init; }
    public int IntervalMinutes { get; init; }
    public DateTimeOffset? LastRunAt { get; init; }
    public bool IsEnabled { get; init; }
    public Guid? AppId { get; init; }
    public string? AppName { get; init; }
    public string? AppPackageName { get; init; }
    public string? UpstreamUrl { get; init; }
    public string? UpstreamLabel { get; init; }
}

public sealed class SourceEditViewModel
{
    public Guid? Id { get; set; }
    public Guid? RepositoryId { get; set; }
    public ImportSourceType Type { get; set; } = ImportSourceType.GitHubRelease;
    public string? Name { get; set; }
    public string? Owner { get; set; }
    public string? Repository { get; set; }
    public string? AssetPattern { get; set; }
    public int MaxAssetSizeMb { get; set; } = 200;
    public string? Url { get; set; }
    public string? Fingerprint { get; set; }
    public string? Packages { get; set; }
    public bool LatestOnly { get; set; } = true;
    public int MaxPackages { get; set; } = 100;
    public bool IncludePrerelease { get; set; }
    public bool TreatPrereleaseAsBeta { get; set; }
    public bool AutoPublish { get; set; }
    public bool IsEnabled { get; set; } = true;
    public int IntervalMinutes { get; set; } = 360;
    public Guid? AppId { get; set; }
    public string? AppName { get; set; }
    public IReadOnlyList<App> Apps { get; set; } = [];
}

