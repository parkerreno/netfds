using System.Text.Json.Serialization;

namespace Netfds.Core.Fdroid;

public sealed class Entry
{
    [JsonPropertyName("timestamp")]
    public long Timestamp { get; set; }

    [JsonPropertyName("version")]
    public long Version { get; set; } = 20002;

    [JsonPropertyName("maxAge")]
    public int? MaxAge { get; set; }

    [JsonPropertyName("index")]
    public EntryFileV2 Index { get; set; } = new();

    [JsonPropertyName("diffs")]
    public Dictionary<string, EntryFileV2> Diffs { get; set; } = [];
}

public sealed class EntryFileV2
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = string.Empty;

    [JsonPropertyName("sha256")]
    public string Sha256 { get; set; } = string.Empty;

    [JsonPropertyName("size")]
    public long Size { get; set; }

    [JsonPropertyName("ipfsCIDv1")]
    public string? IpfsCidV1 { get; set; }

    [JsonPropertyName("numPackages")]
    public int NumPackages { get; set; }
}
