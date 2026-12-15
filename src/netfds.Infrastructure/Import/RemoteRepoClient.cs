using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Netfds.Core.Abstractions;
using Netfds.Core.Fdroid;

namespace Netfds.Infrastructure.Import;

public sealed record RemoteRepo(
    string BaseUrl,
    string Fingerprint,
    Entry Entry,
    IndexV2 Index);

public sealed class RemoteRepoClient(HttpClient httpClient, IJarSigner jarSigner)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<RemoteRepo> LoadAsync(
        string url,
        string? expectedFingerprint,
        CancellationToken cancellationToken = default)
    {
        var baseUrl = url.TrimEnd('/');
        var entryJar = await DownloadAsync($"{baseUrl}/entry.jar", 32 * 1024 * 1024, cancellationToken);

        using (var stream = new MemoryStream(entryJar, writable: false))
        {
            var verification = await jarSigner.VerifyAsync(stream, expectedFingerprint, cancellationToken);
            if (!verification.IsValid || string.IsNullOrWhiteSpace(verification.CertificateSha256))
            {
                throw new InvalidDataException($"Remote entry.jar signature is invalid: {verification.Error}");
            }
        }

        Entry entry;
        using (var archive = new ZipArchive(new MemoryStream(entryJar, writable: false), ZipArchiveMode.Read))
        {
            var entryFile = archive.GetEntry("entry.json")
                ?? throw new InvalidDataException("Remote entry.jar has no entry.json.");
            using var stream = entryFile.Open();
            entry = await JsonSerializer.DeserializeAsync<Entry>(stream, JsonOptions, cancellationToken)
                ?? throw new InvalidDataException("Remote entry.json is invalid.");
        }

        var indexPath = entry.Index.Name.TrimStart('/');
        var indexBytes = await DownloadAsync($"{baseUrl}/{indexPath}", 256 * 1024 * 1024, cancellationToken);
        if (entry.Index.Size > 0 && indexBytes.Length != entry.Index.Size)
        {
            throw new InvalidDataException($"Remote index size mismatch ({indexBytes.Length} != {entry.Index.Size}).");
        }

        var indexSha = Convert.ToHexStringLower(SHA256.HashData(indexBytes));
        if (!string.Equals(indexSha, entry.Index.Sha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException("Remote index SHA-256 mismatch.");
        }

        var index = JsonSerializer.Deserialize<IndexV2>(indexBytes, JsonOptions)
            ?? throw new InvalidDataException("Remote index-v2.json is invalid.");

        using var verifyStream = new MemoryStream(entryJar, writable: false);
        var verified = await jarSigner.VerifyAsync(verifyStream, expectedFingerprint, cancellationToken);
        return new RemoteRepo(baseUrl, verified.CertificateSha256!, entry, index);
    }

    public async Task<byte[]> DownloadAsync(string url, long maxBytes, CancellationToken cancellationToken = default)
    {
        using var response = await httpClient.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        response.EnsureSuccessStatusCode();
        var contentLength = response.Content.Headers.ContentLength;
        if (contentLength is > 0 && contentLength > maxBytes)
        {
            throw new InvalidOperationException($"Remote file is larger than the limit ({contentLength} > {maxBytes}).");
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var memory = new MemoryStream();
        var buffer = new byte[128 * 1024];
        long total = 0;
        int read;
        while ((read = await stream.ReadAsync(buffer, cancellationToken)) > 0)
        {
            total += read;
            if (total > maxBytes)
            {
                throw new InvalidOperationException($"Remote file is larger than the limit ({total} > {maxBytes}).");
            }

            memory.Write(buffer, 0, read);
        }

        return memory.ToArray();
    }
}
