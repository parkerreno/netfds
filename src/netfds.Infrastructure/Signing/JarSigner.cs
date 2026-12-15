using System.IO.Compression;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Netfds.Core.Abstractions;
using Netfds.Infrastructure.Apk;

namespace Netfds.Infrastructure.Signing;

public sealed class JarSigner : IJarSigner
{
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false);

    public Task<JarSignResult> CreateSignedJarAsync(
        Stream data,
        string entryName,
        SigningMaterial signingMaterial,
        Stream output,
        CancellationToken cancellationToken = default)
    {
        using var content = new MemoryStream();
        data.CopyTo(content);
        var contentBytes = content.ToArray();

        var manifest = BuildManifest(entryName, contentBytes);
        var signatureFile = BuildSignatureFile(entryName, manifest);
        var signatureBlock = BuildSignatureBlock(signatureFile, signingMaterial.Certificate);

        using var jar = new MemoryStream();
        using (var archive = new ZipArchive(jar, ZipArchiveMode.Create, leaveOpen: true))
        {
            // MANIFEST.MF must be the first entry for JarInputStream compatibility.
            WriteEntry(archive, "META-INF/MANIFEST.MF", manifest);
            WriteEntry(archive, entryName, contentBytes);
            WriteEntry(archive, $"META-INF/{signingMaterial.Alias}.SF", signatureFile);
            WriteEntry(archive, $"META-INF/{signingMaterial.Alias}.RSA", signatureBlock);
        }

        jar.Position = 0;
        var sha256 = Convert.ToHexStringLower(SHA256.HashData(jar.ToArray()));
        var size = jar.Length;
        jar.Position = 0;
        jar.CopyTo(output);
        return Task.FromResult(new JarSignResult(sha256, size));
    }

    public async Task<JarVerificationResult> VerifyAsync(
        Stream jar,
        string? expectedCertificateSha256,
        CancellationToken cancellationToken = default)
    {
        await Task.CompletedTask;
        try
        {
            using var archive = new ZipArchive(jar, ZipArchiveMode.Read, leaveOpen: true);
            var entry = archive.Entries.FirstOrDefault(x => !x.FullName.StartsWith("META-INF/", StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidDataException("JAR has no data entry.");
            var manifestEntry = archive.GetEntry("META-INF/MANIFEST.MF")
                ?? throw new InvalidDataException("JAR has no MANIFEST.MF.");
            var signatureFileEntry = archive.Entries.FirstOrDefault(x =>
                x.FullName.StartsWith("META-INF/", StringComparison.OrdinalIgnoreCase) &&
                x.FullName.EndsWith(".SF", StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidDataException("JAR has no signature file.");
            var signatureBlockEntry = archive.Entries.FirstOrDefault(x =>
                x.FullName.StartsWith("META-INF/", StringComparison.OrdinalIgnoreCase) &&
                (x.FullName.EndsWith(".RSA", StringComparison.OrdinalIgnoreCase) ||
                 x.FullName.EndsWith(".DSA", StringComparison.OrdinalIgnoreCase) ||
                 x.FullName.EndsWith(".EC", StringComparison.OrdinalIgnoreCase)))
                ?? throw new InvalidDataException("JAR has no signature block.");

            var entryBytes = ReadEntry(entry);
            var manifestBytes = ReadEntry(manifestEntry);
            var signatureFileBytes = ReadEntry(signatureFileEntry);
            var signatureBlockBytes = ReadEntry(signatureBlockEntry);

            VerifyManifest(entry.FullName, entryBytes, manifestBytes);
            VerifySignatureFile(entry.FullName, manifestBytes, signatureFileBytes);

            var decoded = new SignedCms();
            decoded.Decode(signatureBlockBytes);
            SignedCms cms;
            if (decoded.ContentInfo.Content.Length == 0)
            {
                // JAR signature blocks are commonly detached signatures over the .SF file.
                cms = new SignedCms(new ContentInfo(signatureFileBytes), detached: true);
                cms.Decode(signatureBlockBytes);
            }
            else
            {
                cms = decoded;
                if (!cms.ContentInfo.Content.AsSpan().SequenceEqual(signatureFileBytes))
                {
                    return new JarVerificationResult(false, null, "PKCS#7 content does not match the .SF file.");
                }
            }

            cms.CheckSignature(verifySignatureOnly: true);

            if (cms.SignerInfos.Count != 1)
            {
                return new JarVerificationResult(false, null, "JAR must have exactly one signer.");
            }

            var certificate = cms.SignerInfos[0].Certificate;
            if (certificate is null)
            {
                return new JarVerificationResult(false, null, "JAR signature has no certificate.");
            }

            var fingerprint = ApkSignatureReader.Fingerprint(certificate);
            if (!string.IsNullOrWhiteSpace(expectedCertificateSha256) &&
                !string.Equals(fingerprint, expectedCertificateSha256, StringComparison.OrdinalIgnoreCase))
            {
                return new JarVerificationResult(false, fingerprint, "Signing certificate does not match the expected fingerprint.");
            }

            return new JarVerificationResult(true, fingerprint, null);
        }
        catch (Exception ex)
        {
            return new JarVerificationResult(false, null, ex.Message);
        }
    }

    private static byte[] BuildManifest(string entryName, byte[] content)
    {
        var digest = Convert.ToBase64String(SHA256.HashData(content));
        var builder = new StringBuilder();
        builder.Append("Manifest-Version: 1.0\r\n");
        builder.Append("Created-By: netfds\r\n");
        builder.Append("\r\n");
        builder.Append("Name: ").Append(entryName).Append("\r\n");
        builder.Append("SHA-256-Digest: ").Append(digest).Append("\r\n");
        builder.Append("\r\n");
        return Utf8.GetBytes(builder.ToString());
    }

    private static byte[] BuildSignatureFile(string entryName, byte[] manifest)
    {
        var manifestDigest = Convert.ToBase64String(SHA256.HashData(manifest));
        var sectionStart = IndexOf(manifest, Utf8.GetBytes($"Name: {entryName}\r\n"));
        var sectionBytes = manifest.AsSpan(sectionStart).ToArray();
        var sectionDigest = Convert.ToBase64String(SHA256.HashData(sectionBytes));

        var builder = new StringBuilder();
        builder.Append("Signature-Version: 1.0\r\n");
        builder.Append("Created-By: netfds\r\n");
        builder.Append("SHA-256-Digest-Manifest: ").Append(manifestDigest).Append("\r\n");
        builder.Append("\r\n");
        builder.Append("Name: ").Append(entryName).Append("\r\n");
        builder.Append("SHA-256-Digest: ").Append(sectionDigest).Append("\r\n");
        builder.Append("\r\n");
        return Utf8.GetBytes(builder.ToString());
    }

    private static byte[] BuildSignatureBlock(byte[] signatureFile, X509Certificate2 certificate)
    {
        var cms = new SignedCms(new ContentInfo(signatureFile), detached: true);
        var signer = new CmsSigner(certificate)
        {
            IncludeOption = X509IncludeOption.EndCertOnly,
            DigestAlgorithm = new Oid("2.16.840.1.101.3.4.2.1"),
        };
        cms.ComputeSignature(signer, silent: true);
        return cms.Encode();
    }

    private static void WriteEntry(ZipArchive archive, string name, byte[] content)
    {
        var entry = archive.CreateEntry(name, CompressionLevel.Optimal);
        using var stream = entry.Open();
        stream.Write(content);
    }

    private static byte[] ReadEntry(ZipArchiveEntry entry)
    {
        using var stream = entry.Open();
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    private static void VerifyManifest(string entryName, byte[] content, byte[] manifest)
    {
        var text = Utf8.GetString(manifest);
        var expected = Convert.ToBase64String(SHA256.HashData(content));
        var marker = $"Name: {entryName}\r\nSHA-256-Digest: ";
        var index = text.IndexOf(marker, StringComparison.Ordinal);
        if (index < 0)
        {
            throw new InvalidDataException("Manifest has no digest for the data entry.");
        }

        var start = index + marker.Length;
        var end = text.IndexOf("\r\n", start, StringComparison.Ordinal);
        var actual = end < 0 ? text[start..] : text[start..end];
        if (!CryptographicOperations.FixedTimeEquals(Utf8.GetBytes(actual), Utf8.GetBytes(expected)))
        {
            throw new InvalidDataException("Manifest digest does not match the data entry.");
        }
    }

    private static void VerifySignatureFile(string entryName, byte[] manifest, byte[] signatureFile)
    {
        var text = Utf8.GetString(signatureFile);
        var expectedManifestDigest = Convert.ToBase64String(SHA256.HashData(manifest));
        if (!text.Contains($"SHA-256-Digest-Manifest: {expectedManifestDigest}", StringComparison.Ordinal))
        {
            throw new InvalidDataException("Signature file manifest digest does not match.");
        }

        var sectionStart = text.IndexOf($"Name: {entryName}\r\n", StringComparison.Ordinal);
        if (sectionStart < 0)
        {
            throw new InvalidDataException("Signature file has no section for the data entry.");
        }

        var digestStart = text.IndexOf("SHA-256-Digest: ", sectionStart, StringComparison.Ordinal);
        if (digestStart < 0)
        {
            throw new InvalidDataException("Signature file has no entry digest.");
        }

        digestStart += "SHA-256-Digest: ".Length;
        var digestEnd = text.IndexOf("\r\n", digestStart, StringComparison.Ordinal);
        var sectionDigest = digestEnd < 0 ? text[digestStart..] : text[digestStart..digestEnd];

        var manifestSectionStart = IndexOf(manifest, Utf8.GetBytes($"Name: {entryName}\r\n"));
        var manifestSection = manifest.AsSpan(manifestSectionStart).ToArray();
        var expectedSectionDigest = Convert.ToBase64String(SHA256.HashData(manifestSection));
        if (!string.Equals(sectionDigest, expectedSectionDigest, StringComparison.Ordinal))
        {
            throw new InvalidDataException("Signature file entry digest does not match.");
        }
    }

    private static int IndexOf(byte[] haystack, byte[] needle)
    {
        return haystack.AsSpan().IndexOf(needle);
    }
}
