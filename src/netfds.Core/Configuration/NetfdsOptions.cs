namespace Netfds.Core.Configuration;

public sealed class NetfdsOptions
{
    public string DataDirectory { get; set; } = "data";
    public string PublicBaseUrl { get; set; } = "http://localhost:5240";
    public string RepoPathPrefix { get; set; } = "/fdroid";
    public string DefaultRepoSlug { get; set; } = "main";
    public string DefaultLocale { get; set; } = "en-US";
    public long MaxUploadBytes { get; set; } = 209_715_200;
    public int PublishDebounceSeconds { get; set; } = 3;
    public int KeepIndexDiffs { get; set; } = 10;
    public int RetainOutputVersions { get; set; } = 3;
    public bool EnableHttpsRedirection { get; set; } = true;
}

public sealed class StorageOptions
{
    public string BlobDirectory { get; set; } = string.Empty;
    public string RepoDirectory { get; set; } = string.Empty;
}

public sealed class DatabaseOptions
{
    public string Provider { get; set; } = "Sqlite";
}

public sealed class LocalAdminOptions
{
    public string Username { get; set; } = "admin";
    public string Password { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
}

public sealed class OidcOptions
{
    public string? Authority { get; set; }
    public string? ClientId { get; set; }
    public string? ClientSecret { get; set; }
    /// <summary>Optional provider end-session URL used by the admin sign-out button.</summary>
    public string? LogoutUrl { get; set; }
    public string[] Scopes { get; set; } = ["openid", "profile", "email"];
    public string RoleClaimType { get; set; } = "roles";
    public string AdminRole { get; set; } = "netfds-admin";
    public string[] AdminEmails { get; set; } = [];
    public string[] AdminSubjects { get; set; } = [];
    public bool RequireHttpsMetadata { get; set; } = true;
}

public sealed class AuthOptions
{
    public string Mode { get; set; } = "Auto";
    public LocalAdminOptions Admin { get; set; } = new();
    public OidcOptions Oidc { get; set; } = new();
}

public sealed class GitHubOptions
{
    public string? Token { get; set; }
    public string UserAgent { get; set; } = "netfds/1.0";
}
