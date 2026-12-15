using System.Text.Json.Serialization;

namespace Netfds.Core.Fdroid;

public sealed class IndexV2
{
    [JsonPropertyName("repo")]
    public RepoV2 Repo { get; set; } = new();

    [JsonPropertyName("packages")]
    public Dictionary<string, PackageV2> Packages { get; set; } = [];
}

public sealed class RepoV2
{
    [JsonPropertyName("name")]
    public Dictionary<string, string>? Name { get; set; }

    [JsonPropertyName("description")]
    public Dictionary<string, string>? Description { get; set; }

    [JsonPropertyName("icon")]
    public Dictionary<string, FileV2>? Icon { get; set; }

    [JsonPropertyName("address")]
    public string Address { get; set; } = string.Empty;

    [JsonPropertyName("webBaseUrl")]
    public string? WebBaseUrl { get; set; }

    [JsonPropertyName("mirrors")]
    public List<MirrorV2>? Mirrors { get; set; }

    [JsonPropertyName("timestamp")]
    public long Timestamp { get; set; }

    [JsonPropertyName("antiFeatures")]
    public Dictionary<string, AntiFeatureV2>? AntiFeatures { get; set; }

    [JsonPropertyName("categories")]
    public Dictionary<string, CategoryV2>? Categories { get; set; }

    [JsonPropertyName("releaseChannels")]
    public Dictionary<string, ReleaseChannelV2>? ReleaseChannels { get; set; }
}

public sealed class MirrorV2
{
    [JsonPropertyName("url")]
    public string Url { get; set; } = string.Empty;

    [JsonPropertyName("countryCode")]
    public string? CountryCode { get; set; }

    [JsonPropertyName("dnsA")]
    public List<string>? DnsA { get; set; }

    [JsonPropertyName("dnsAAAA")]
    public List<string>? DnsAAAA { get; set; }
}

public sealed class AntiFeatureV2
{
    [JsonPropertyName("icon")]
    public Dictionary<string, FileV2>? Icon { get; set; }

    [JsonPropertyName("name")]
    public Dictionary<string, string> Name { get; set; } = [];

    [JsonPropertyName("description")]
    public Dictionary<string, string>? Description { get; set; }
}

public sealed class CategoryV2
{
    [JsonPropertyName("icon")]
    public Dictionary<string, FileV2>? Icon { get; set; }

    [JsonPropertyName("name")]
    public Dictionary<string, string> Name { get; set; } = [];

    [JsonPropertyName("description")]
    public Dictionary<string, string>? Description { get; set; }
}

public sealed class ReleaseChannelV2
{
    [JsonPropertyName("name")]
    public Dictionary<string, string> Name { get; set; } = [];

    [JsonPropertyName("description")]
    public Dictionary<string, string>? Description { get; set; }
}

public sealed class FileV2
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("sha256")]
    public string? Sha256 { get; set; }

    [JsonPropertyName("size")]
    public long? Size { get; set; }

    [JsonPropertyName("ipfsCIDv1")]
    public string? IpfsCidV1 { get; set; }
}

public sealed class PackageV2
{
    [JsonPropertyName("metadata")]
    public MetadataV2 Metadata { get; set; } = new();

    [JsonPropertyName("versions")]
    public Dictionary<string, PackageVersionV2> Versions { get; set; } = [];
}

public sealed class MetadataV2
{
    [JsonPropertyName("name")]
    public Dictionary<string, string>? Name { get; set; }

    [JsonPropertyName("summary")]
    public Dictionary<string, string>? Summary { get; set; }

    [JsonPropertyName("description")]
    public Dictionary<string, string>? Description { get; set; }

    [JsonPropertyName("added")]
    public long Added { get; set; }

    [JsonPropertyName("lastUpdated")]
    public long LastUpdated { get; set; }

    [JsonPropertyName("webSite")]
    public string? WebSite { get; set; }

    [JsonPropertyName("changelog")]
    public string? Changelog { get; set; }

    [JsonPropertyName("license")]
    public string? License { get; set; }

    [JsonPropertyName("sourceCode")]
    public string? SourceCode { get; set; }

    [JsonPropertyName("issueTracker")]
    public string? IssueTracker { get; set; }

    [JsonPropertyName("translation")]
    public string? Translation { get; set; }

    [JsonPropertyName("preferredSigner")]
    public string? PreferredSigner { get; set; }

    [JsonPropertyName("categories")]
    public List<string>? Categories { get; set; }

    [JsonPropertyName("authorName")]
    public string? AuthorName { get; set; }

    [JsonPropertyName("authorEmail")]
    public string? AuthorEmail { get; set; }

    [JsonPropertyName("authorWebSite")]
    public string? AuthorWebSite { get; set; }

    [JsonPropertyName("authorPhone")]
    public string? AuthorPhone { get; set; }

    [JsonPropertyName("donate")]
    public List<string>? Donate { get; set; }

    [JsonPropertyName("liberapayID")]
    public string? LiberapayId { get; set; }

    [JsonPropertyName("liberapay")]
    public string? Liberapay { get; set; }

    [JsonPropertyName("openCollective")]
    public string? OpenCollective { get; set; }

    [JsonPropertyName("bitcoin")]
    public string? Bitcoin { get; set; }

    [JsonPropertyName("litecoin")]
    public string? Litecoin { get; set; }

    [JsonPropertyName("flattrID")]
    public string? FlattrId { get; set; }

    [JsonPropertyName("icon")]
    public Dictionary<string, FileV2>? Icon { get; set; }

    [JsonPropertyName("featureGraphic")]
    public Dictionary<string, FileV2>? FeatureGraphic { get; set; }

    [JsonPropertyName("promoGraphic")]
    public Dictionary<string, FileV2>? PromoGraphic { get; set; }

    [JsonPropertyName("tvBanner")]
    public Dictionary<string, FileV2>? TvBanner { get; set; }

    [JsonPropertyName("video")]
    public Dictionary<string, string>? Video { get; set; }

    [JsonPropertyName("screenshots")]
    public ScreenshotsV2? Screenshots { get; set; }
}

public sealed class ScreenshotsV2
{
    [JsonPropertyName("phone")]
    public Dictionary<string, List<FileV2>>? Phone { get; set; }

    [JsonPropertyName("sevenInch")]
    public Dictionary<string, List<FileV2>>? SevenInch { get; set; }

    [JsonPropertyName("tenInch")]
    public Dictionary<string, List<FileV2>>? TenInch { get; set; }

    [JsonPropertyName("wear")]
    public Dictionary<string, List<FileV2>>? Wear { get; set; }

    [JsonPropertyName("tv")]
    public Dictionary<string, List<FileV2>>? Tv { get; set; }
}

public sealed class PackageVersionV2
{
    [JsonPropertyName("added")]
    public long Added { get; set; }

    [JsonPropertyName("file")]
    public FileV1 File { get; set; } = new();

    [JsonPropertyName("src")]
    public FileV2? Src { get; set; }

    [JsonPropertyName("manifest")]
    public ManifestV2 Manifest { get; set; } = new();

    [JsonPropertyName("releaseChannels")]
    public List<string>? ReleaseChannels { get; set; }

    [JsonPropertyName("antiFeatures")]
    public Dictionary<string, Dictionary<string, string>>? AntiFeatures { get; set; }

    [JsonPropertyName("whatsNew")]
    public Dictionary<string, string>? WhatsNew { get; set; }
}

public sealed class FileV1
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("sha256")]
    public string Sha256 { get; set; } = string.Empty;

    [JsonPropertyName("size")]
    public long? Size { get; set; }

    [JsonPropertyName("ipfsCIDv1")]
    public string? IpfsCidV1 { get; set; }
}

public sealed class ManifestV2
{
    [JsonPropertyName("versionName")]
    public string VersionName { get; set; } = string.Empty;

    [JsonPropertyName("versionCode")]
    public long VersionCode { get; set; }

    [JsonPropertyName("usesSdk")]
    public UsesSdkV2? UsesSdk { get; set; }

    [JsonPropertyName("maxSdkVersion")]
    public int? MaxSdkVersion { get; set; }

    [JsonPropertyName("signer")]
    public SignerV2? Signer { get; set; }

    [JsonPropertyName("usesPermission")]
    public List<PermissionV2>? UsesPermission { get; set; }

    [JsonPropertyName("usesPermissionSdk23")]
    public List<PermissionV2>? UsesPermissionSdk23 { get; set; }

    [JsonPropertyName("nativecode")]
    public List<string>? NativeCode { get; set; }

    [JsonPropertyName("features")]
    public List<FeatureV2>? Features { get; set; }
}

public sealed class UsesSdkV2
{
    [JsonPropertyName("minSdkVersion")]
    public int MinSdkVersion { get; set; }

    [JsonPropertyName("targetSdkVersion")]
    public int TargetSdkVersion { get; set; }
}

public sealed class SignerV2
{
    [JsonPropertyName("sha256")]
    public List<string> Sha256 { get; set; } = [];

    [JsonPropertyName("hasMultipleSigners")]
    public bool HasMultipleSigners { get; set; }
}

public sealed class PermissionV2
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("maxSdkVersion")]
    public int? MaxSdkVersion { get; set; }
}

public sealed class FeatureV2
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;
}
