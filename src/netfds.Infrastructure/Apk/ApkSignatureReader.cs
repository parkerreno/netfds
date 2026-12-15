using System.Buffers.Binary;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Security.Cryptography.Pkcs;
using System.Security.Cryptography.X509Certificates;
using AlphaOmega.Debug;

namespace Netfds.Infrastructure.Apk;

public static class ApkSignatureReader
{
    private static readonly byte[] SigningBlockMagic = "APK Sig Block 42"u8.ToArray();

    public static IReadOnlyList<string> GetSignerFingerprints(byte[] apkBytes, ZipArchive archive, ApkFile? apk)
    {
        var certificates = new Dictionary<string, X509Certificate2>(StringComparer.OrdinalIgnoreCase);

        foreach (var certificate in ReadSigningBlockCertificates(apkBytes))
        {
            certificates[Fingerprint(certificate)] = certificate;
        }

        foreach (var entry in archive.Entries)
        {
            var name = entry.FullName;
            if (!name.StartsWith("META-INF/", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var extension = Path.GetExtension(name).ToUpperInvariant();
            if (extension is not (".RSA" or ".DSA" or ".EC"))
            {
                continue;
            }

            try
            {
                using var stream = entry.Open();
                using var memory = new MemoryStream();
                stream.CopyTo(memory);
                var cms = new SignedCms();
                cms.Decode(memory.ToArray());
                foreach (var certificate in cms.Certificates)
                {
                    certificates[Fingerprint(certificate)] = certificate;
                }
            }
            catch
            {
                // A malformed signature block should not make the APK unimportable.
            }
        }

        return certificates.Keys.OrderBy(x => x, StringComparer.Ordinal).ToList();
    }

    public static string Fingerprint(X509Certificate2 certificate)
    {
        return Convert.ToHexStringLower(SHA256.HashData(certificate.RawData));
    }

    private static IReadOnlyList<X509Certificate2> ReadSigningBlockCertificates(byte[] data)
    {
        var result = new List<X509Certificate2>();
        var eocd = FindEndOfCentralDirectory(data, out var centralDirectoryOffset, out _);
        if (eocd < 0 || centralDirectoryOffset < 32 || centralDirectoryOffset > data.Length)
        {
            return result;
        }

        try
        {
            var blockSize = BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(centralDirectoryOffset - 8));
            var blockStart = centralDirectoryOffset - checked((int)blockSize) - 8;
            if (blockStart < 0 || centralDirectoryOffset - 16 < 0)
            {
                return result;
            }

            var magic = data.AsSpan(centralDirectoryOffset - 16, 16);
            if (!magic.SequenceEqual(SigningBlockMagic))
            {
                return result;
            }

            var position = blockStart + 8;
            var end = centralDirectoryOffset - 24;
            while (position + 12 <= end)
            {
                var pairLength = BinaryPrimitives.ReadUInt64LittleEndian(data.AsSpan(position));
                if (pairLength < 4 || position + 8 + (long)pairLength > end + 8)
                {
                    break;
                }

                var id = BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(position + 8));
                var valueStart = position + 12;
                var valueLength = checked((int)pairLength - 4);
                if (id is 0x7109871A or 0xF05368C0 or 0x1B93AD61)
                {
                    ReadSchemeCertificates(data.AsSpan(valueStart, valueLength), result);
                }

                position = valueStart + valueLength;
            }
        }
        catch
        {
            // Ignore malformed signing blocks; the caller will warn about a missing signer.
        }

        return result;
    }

    private static void ReadSchemeCertificates(ReadOnlySpan<byte> value, List<X509Certificate2> result)
    {
        var offset = 0;
        if (!TryReadUInt32(value, ref offset, out var signersLength) || signersLength > value.Length - offset)
        {
            return;
        }

        var signersEnd = offset + (int)signersLength;
        while (offset < signersEnd)
        {
            if (!TryReadUInt32(value, ref offset, out var signerLength) || signerLength > value.Length - offset)
            {
                return;
            }

            var signer = value.Slice(offset, (int)signerLength);
            offset += (int)signerLength;

            var signerOffset = 0;
            if (!TryReadUInt32(signer, ref signerOffset, out var signedDataLength) || signedDataLength > signer.Length - signerOffset)
            {
                continue;
            }

            var signedData = signer.Slice(signerOffset, (int)signedDataLength);
            var signedOffset = 0;
            if (!TryReadUInt32(signedData, ref signedOffset, out var digestsLength) || digestsLength > signedData.Length - signedOffset)
            {
                continue;
            }

            signedOffset += (int)digestsLength;
            if (!TryReadUInt32(signedData, ref signedOffset, out var certificatesLength) ||
                certificatesLength > signedData.Length - signedOffset)
            {
                continue;
            }

            var certificatesEnd = signedOffset + (int)certificatesLength;
            while (signedOffset < certificatesEnd)
            {
                if (!TryReadUInt32(signedData, ref signedOffset, out var certificateLength) ||
                    certificateLength > signedData.Length - signedOffset)
                {
                    break;
                }

                try
                {
                    result.Add(X509CertificateLoader.LoadCertificate(signedData.Slice(signedOffset, (int)certificateLength)));
                }
                catch
                {
                    // Skip malformed certificates.
                }

                signedOffset += (int)certificateLength;
            }
        }
    }

    private static int FindEndOfCentralDirectory(byte[] data, out int centralDirectoryOffset, out int centralDirectorySize)
    {
        centralDirectoryOffset = 0;
        centralDirectorySize = 0;
        var start = Math.Max(0, data.Length - 65_557);
        for (var i = data.Length - 22; i >= start; i--)
        {
            if (BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(i)) != 0x06054B50)
            {
                continue;
            }

            centralDirectorySize = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(i + 12));
            centralDirectoryOffset = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(i + 16));
            return i;
        }

        return -1;
    }

    private static bool TryReadUInt32(ReadOnlySpan<byte> data, ref int offset, out uint value)
    {
        if (offset + 4 > data.Length)
        {
            value = 0;
            return false;
        }

        value = BinaryPrimitives.ReadUInt32LittleEndian(data[offset..]);
        offset += 4;
        return true;
    }
}
