namespace Netfds.Core.Models;

public sealed record ApkPermission(string Name, int? MaxSdkVersion);

public sealed record ApkInspectionResult
{
    public required string PackageName { get; init; }
    public required long VersionCode { get; init; }
    public required string VersionName { get; init; }
    public string? Label { get; init; }
    public string? LabelLocale { get; init; }
    public int? MinSdk { get; init; }
    public int? TargetSdk { get; init; }
    public int? MaxSdk { get; init; }
    public IReadOnlyList<string> NativeCodes { get; init; } = [];
    public IReadOnlyList<string> SignerSha256 { get; init; } = [];
    public bool HasMultipleSigners { get; init; }
    public IReadOnlyList<ApkPermission> Permissions { get; init; } = [];
    public IReadOnlyList<ApkPermission> PermissionsSdk23 { get; init; } = [];
    public IReadOnlyList<string> Features { get; init; } = [];
    public bool Debuggable { get; init; }
    public bool TestOnly { get; init; }
    public byte[]? IconBytes { get; init; }
    public string? IconContentType { get; init; }
    public IReadOnlyList<string> Warnings { get; init; } = [];
}
