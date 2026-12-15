using System.Globalization;
using System.IO.Compression;
using AlphaOmega.Debug;
using AlphaOmega.Debug.Arsc;
using AlphaOmega.Debug.Manifest;
using Netfds.Core.Abstractions;
using Netfds.Core.Models;
using ApkPermission = Netfds.Core.Models.ApkPermission;

namespace Netfds.Infrastructure.Apk;

public sealed class AlphaOmegaApkInspector : IApkInspector
{
    public async Task<ApkInspectionResult> InspectAsync(Stream apk, CancellationToken cancellationToken = default)
    {
        byte[] bytes;
        if (apk is MemoryStream memoryStream && memoryStream.Position == 0 && memoryStream.TryGetBuffer(out var buffer) && buffer.Array is not null)
        {
            bytes = buffer.ToArray();
        }
        else
        {
            using var copy = new MemoryStream();
            await apk.CopyToAsync(copy, cancellationToken);
            bytes = copy.ToArray();
        }

        using var archive = new ZipArchive(new MemoryStream(bytes, writable: false), ZipArchiveMode.Read);
        var manifestEntry = archive.GetEntry("AndroidManifest.xml")
            ?? throw new InvalidDataException("APK has no AndroidManifest.xml.");
        byte[] manifestBytes;
        using (var stream = manifestEntry.Open())
        using (var copy = new MemoryStream())
        {
            await stream.CopyToAsync(copy, cancellationToken);
            manifestBytes = copy.ToArray();
        }

        var document = AxmlParser.Parse(manifestBytes);
        var root = document.Root;
        var warnings = new List<string>();

        string? packageName = root.FindAttribute("package")?.AsString();
        long? versionCode = ParseLong(root.FindAttribute("versionCode"));
        string? versionName = ResolveAttributeString(root.FindAttribute("versionName"), archive, null);

        ApkFile? apkFile = null;
        try
        {
            apkFile = new ApkFile(new MemoryStream(bytes, writable: false));
            if (!apkFile.IsValid)
            {
                warnings.Add("AlphaOmega.ApkReader reported the APK as invalid.");
            }

            packageName ??= apkFile.AndroidManifest?.Package;
            if (versionCode is null && long.TryParse(apkFile.AndroidManifest?.VersionCode, out var parsedVersionCode))
            {
                versionCode = parsedVersionCode;
            }

            if (string.IsNullOrWhiteSpace(versionName))
            {
                versionName = apkFile.AndroidManifest?.VersionName;
            }
        }
        catch (Exception ex)
        {
            warnings.Add($"Typed manifest parse failed: {ex.Message}");
        }

        if (string.IsNullOrWhiteSpace(packageName))
        {
            throw new InvalidDataException("APK manifest has no package name.");
        }

        if (versionCode is null or <= 0)
        {
            throw new InvalidDataException("APK manifest has no positive versionCode.");
        }

        if (string.IsNullOrWhiteSpace(versionName))
        {
            versionName = versionCode.Value.ToString(CultureInfo.InvariantCulture);
        }

        if (versionName.StartsWith('@'))
        {
            versionName = ResolveResourceString(apkFile, versionName) ?? versionName.TrimStart('@');
        }

        var usesSdk = root.Children.FirstOrDefault(x => x.Name.Equals("uses-sdk", StringComparison.Ordinal));
        var minSdk = ParseInt(usesSdk?.FindAttribute("minSdkVersion"));
        var targetSdk = ParseInt(usesSdk?.FindAttribute("targetSdkVersion"));
        var maxSdk = ParseInt(usesSdk?.FindAttribute("maxSdkVersion"));

        var application = root.Children.FirstOrDefault(x => x.Name.Equals("application", StringComparison.Ordinal));
        var labelAttribute = application?.FindAttribute("label");
        var label = ResolveAttributeString(labelAttribute, archive, apkFile);
        if (string.IsNullOrWhiteSpace(label) && apkFile?.AndroidManifest?.Application?.Label is { Length: > 0 } typedLabel)
        {
            label = typedLabel.StartsWith('@') ? ResolveResourceString(apkFile, typedLabel) : typedLabel;
        }

        var iconAttribute = application?.FindAttribute("icon");
        var iconPath = ResolveAttributeFilePath(iconAttribute, archive, apkFile);
        if (string.IsNullOrWhiteSpace(iconPath) && apkFile?.AndroidManifest?.Application?.Icon is { Length: > 0 } typedIcon)
        {
            iconPath = ResolveResourceFilePath(apkFile, typedIcon, archive);
        }

        if (iconPath is null || iconPath.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
        {
            iconPath = FindFallbackIcon(archive);
        }

        var iconBytes = iconPath is null ? null : ReadZipEntry(archive, iconPath);
        var iconContentType = iconPath is null ? null : GetImageContentType(iconPath);
        if (iconBytes is null)
        {
            warnings.Add("No launcher icon could be extracted.");
        }

        var permissions = ReadPermissions(root, "uses-permission");
        var permissionsSdk23 = ReadPermissions(root, "uses-permission-sdk-23");
        if (permissions.Count == 0 && apkFile?.AndroidManifest?.UsesPermission is { } typedPermissions)
        {
            permissions = typedPermissions
                .Select(x => new ApkPermission(x.Name ?? string.Empty, x.MaxSdkVersion))
                .Where(x => !string.IsNullOrWhiteSpace(x.Name))
                .ToList();
        }

        if (permissionsSdk23.Count == 0 && apkFile?.AndroidManifest?.UsesPermissionSdk23 is { } typedPermissions23)
        {
            permissionsSdk23 = typedPermissions23
                .Select(x => new ApkPermission(x.Name ?? string.Empty, x.MaxSdkVersion))
                .Where(x => !string.IsNullOrWhiteSpace(x.Name))
                .ToList();
        }

        var features = root.Children
            .Where(x => x.Name.Equals("uses-feature", StringComparison.Ordinal))
            .Select(x => x.FindAttribute("name")?.AsString())
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x!)
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (features.Count == 0 && apkFile?.AndroidManifest?.UsesFeature is { } typedFeatures)
        {
            features = typedFeatures
                .Select(x => x.Name)
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x!)
                .Distinct(StringComparer.Ordinal)
                .ToList();
        }

        var nativeCodes = archive.Entries
            .Select(x => x.FullName)
            .Where(x => x.StartsWith("lib/", StringComparison.Ordinal))
            .Select(x => x.Split('/'))
            .Where(x => x.Length > 2 && x[1].Length > 0)
            .Select(x => x[1])
            .Distinct(StringComparer.Ordinal)
            .OrderBy(x => x, StringComparer.Ordinal)
            .ToList();

        IReadOnlyList<string> signerFingerprints = [];
        try
        {
            signerFingerprints = ApkSignatureReader.GetSignerFingerprints(bytes, archive, apkFile);
        }
        catch (Exception ex)
        {
            warnings.Add($"Signature parse failed: {ex.Message}");
        }

        if (signerFingerprints.Count == 0)
        {
            warnings.Add("No APK signing certificate could be read.");
        }

        var debuggable = application?.FindAttribute("debuggable")?.AsString() is "true" ||
                         apkFile?.AndroidManifest?.Application?.Debuggable == true;
        var testOnly = application?.FindAttribute("testOnly")?.AsString() is "true" ||
                       apkFile?.AndroidManifest?.Application?.TestOnly == true;

        if (debuggable)
        {
            warnings.Add("APK is debuggable.");
        }

        if (testOnly)
        {
            warnings.Add("APK is testOnly.");
        }

        if (signerFingerprints.Count > 1)
        {
            warnings.Add("APK has more than one signer certificate.");
        }

        apkFile?.Dispose();

        return new ApkInspectionResult
        {
            PackageName = packageName,
            VersionCode = versionCode.Value,
            VersionName = versionName,
            Label = label,
            MinSdk = minSdk,
            TargetSdk = targetSdk,
            MaxSdk = maxSdk,
            NativeCodes = nativeCodes,
            SignerSha256 = signerFingerprints,
            HasMultipleSigners = signerFingerprints.Count > 1,
            Permissions = permissions,
            PermissionsSdk23 = permissionsSdk23,
            Features = features,
            Debuggable = debuggable,
            TestOnly = testOnly,
            IconBytes = iconBytes,
            IconContentType = iconContentType,
            Warnings = warnings,
        };
    }

    private static List<ApkPermission> ReadPermissions(AxmlElement root, string elementName)
    {
        return root.Children
            .Where(x => x.Name.Equals(elementName, StringComparison.Ordinal))
            .Select(x => new ApkPermission(
                x.FindAttribute("name")?.AsString() ?? string.Empty,
                ParseInt(x.FindAttribute("maxSdkVersion"))))
            .Where(x => !string.IsNullOrWhiteSpace(x.Name))
            .DistinctBy(x => (x.Name, x.MaxSdkVersion))
            .ToList();
    }

    private static string? ResolveAttributeString(AxmlAttribute? attribute, ZipArchive archive, ApkFile? apk)
    {
        if (attribute is null)
        {
            return null;
        }

        if (attribute.Type == 0x01)
        {
            return ResolveResourceString(apk, $"@0x{attribute.Data:X8}");
        }

        return attribute.AsString();
    }

    private static string? ResolveAttributeFilePath(AxmlAttribute? attribute, ZipArchive archive, ApkFile? apk)
    {
        if (attribute is null)
        {
            return null;
        }

        if (attribute.Type == 0x01)
        {
            return ResolveResourceFilePath(apk, $"@0x{attribute.Data:X8}", archive);
        }

        var value = attribute.AsString();
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        return archive.GetEntry(value) is not null ? value : null;
    }

    private static string? ResolveResourceString(ApkFile? apk, string reference)
    {
        var id = ParseResourceReference(reference);
        if (id is null || apk?.Resources?.ResourceMap is null ||
            !apk.Resources.ResourceMap.TryGetValue(id.Value, out var rows))
        {
            return null;
        }

        foreach (var row in rows)
        {
            if (row.DataType == AlphaOmega.Debug.ArscApi.DATA_TYPE.STRING && !string.IsNullOrEmpty(row.Value))
            {
                return row.Value;
            }
        }

        return null;
    }

    private static string? ResolveResourceFilePath(ApkFile? apk, string reference, ZipArchive archive)
    {
        var id = ParseResourceReference(reference);
        if (id is null || apk?.Resources?.ResourceMap is null ||
            !apk.Resources.ResourceMap.TryGetValue(id.Value, out var rows))
        {
            return null;
        }

        foreach (var row in rows)
        {
            if (row.DataType == AlphaOmega.Debug.ArscApi.DATA_TYPE.STRING &&
                !string.IsNullOrEmpty(row.Value) &&
                archive.GetEntry(row.Value) is not null)
            {
                return row.Value;
            }
        }

        return rows
            .Where(x => x.DataType == AlphaOmega.Debug.ArscApi.DATA_TYPE.STRING && !string.IsNullOrWhiteSpace(x.Value))
            .Select(x => x.Value)
            .FirstOrDefault(x => x.EndsWith(".xml", StringComparison.OrdinalIgnoreCase));
    }

    private static int? ParseResourceReference(string value)
    {
        var text = value.Trim();
        if (text.StartsWith('@'))
        {
            text = text[1..];
        }

        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
        {
            text = text[2..];
        }

        return int.TryParse(text, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var id) ? id : null;
    }

    private static string? FindFallbackIcon(ZipArchive archive)
    {
        static int DensityRank(string path)
        {
            if (path.Contains("xxxhdpi", StringComparison.OrdinalIgnoreCase)) return 7;
            if (path.Contains("xxhdpi", StringComparison.OrdinalIgnoreCase)) return 6;
            if (path.Contains("xhdpi", StringComparison.OrdinalIgnoreCase)) return 5;
            if (path.Contains("hdpi", StringComparison.OrdinalIgnoreCase)) return 4;
            if (path.Contains("mdpi", StringComparison.OrdinalIgnoreCase)) return 3;
            if (path.Contains("ldpi", StringComparison.OrdinalIgnoreCase)) return 2;
            if (path.Contains("anydpi", StringComparison.OrdinalIgnoreCase)) return 1;
            return 0;
        }

        static bool IsImage(string path) =>
            path.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
            path.EndsWith(".webp", StringComparison.OrdinalIgnoreCase) ||
            path.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase);

        static bool LooksLikeLauncher(string path) =>
            path.Contains("ic_launcher", StringComparison.OrdinalIgnoreCase) ||
            path.Contains("app_icon", StringComparison.OrdinalIgnoreCase) ||
            path.Contains("icon", StringComparison.OrdinalIgnoreCase);

        var candidates = archive.Entries
            .Select(x => x.FullName)
            .Where(x => x.StartsWith("res/", StringComparison.Ordinal) && IsImage(x))
            .OrderByDescending(x => LooksLikeLauncher(x))
            .ThenByDescending(x => x.StartsWith("res/mipmap", StringComparison.OrdinalIgnoreCase))
            .ThenByDescending(DensityRank)
            .ThenBy(x => x, StringComparer.Ordinal)
            .ToList();

        return candidates.FirstOrDefault();
    }

    private static byte[]? ReadZipEntry(ZipArchive archive, string path)
    {
        var entry = archive.GetEntry(path);
        if (entry is null || entry.Length > 10 * 1024 * 1024)
        {
            return null;
        }

        using var stream = entry.Open();
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    private static string GetImageContentType(string path)
    {
        if (path.EndsWith(".webp", StringComparison.OrdinalIgnoreCase)) return "image/webp";
        if (path.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase)) return "image/jpeg";
        return "image/png";
    }

    private static int? ParseInt(AxmlAttribute? attribute)
    {
        return attribute?.AsInt32();
    }

    private static long? ParseLong(AxmlAttribute? attribute)
    {
        if (attribute is null)
        {
            return null;
        }

        if (attribute.Type is 0x10 or 0x11)
        {
            return unchecked((uint)attribute.Data);
        }

        return long.TryParse(attribute.AsString(), out var value) ? value : null;
    }
}
