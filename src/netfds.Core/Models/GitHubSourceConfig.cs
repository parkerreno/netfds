namespace Netfds.Core.Models;

public sealed class GitHubSourceConfig
{
    public string Owner { get; set; } = string.Empty;
    public string Repository { get; set; } = string.Empty;
    public string AssetPattern { get; set; } = "*.apk";
    public bool IncludePrerelease { get; set; }
    public bool TreatPrereleaseAsBeta { get; set; }
    public bool AutoPublish { get; set; }
    public bool AutoCreateApps { get; set; } = true;
    public int MaxReleases { get; set; } = 1;
    public int MaxAssetsPerRun { get; set; } = 10;
    public long MaxAssetBytes { get; set; } = 209_715_200;
}
