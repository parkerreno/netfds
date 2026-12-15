namespace Netfds.Core.Models;

public sealed class MirrorSourceConfig
{
    public string Url { get; set; } = string.Empty;
    public string? Fingerprint { get; set; }
    public List<string> Packages { get; set; } = [];
    public bool LatestOnly { get; set; } = true;
    public int MaxPackages { get; set; } = 100;
}
