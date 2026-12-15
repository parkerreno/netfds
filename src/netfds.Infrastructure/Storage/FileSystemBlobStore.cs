using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using Netfds.Core.Abstractions;
using Netfds.Core.Configuration;

namespace Netfds.Infrastructure.Storage;

public sealed class FileSystemBlobStore : IBlobStore
{
    private const int BufferSize = 128 * 1024;
    private readonly string _root;

    public FileSystemBlobStore(IOptions<StorageOptions> options)
    {
        _root = Path.GetFullPath(options.Value.BlobDirectory);
        Directory.CreateDirectory(_root);
    }

    public async Task<BlobWriteResult> SaveAsync(
        Stream source,
        string? originalFileName,
        string contentType,
        CancellationToken cancellationToken = default)
    {
        var tempPath = Path.Combine(_root, ".incoming", $"{Guid.CreateVersion7():N}.tmp");
        Directory.CreateDirectory(Path.GetDirectoryName(tempPath)!);

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long size = 0;
        await using (var destination = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, BufferSize, useAsync: true))
        {
            var buffer = new byte[BufferSize];
            int read;
            while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
            {
                await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
                hash.AppendData(buffer, 0, read);
                size += read;
            }
        }

        var sha256 = Convert.ToHexStringLower(hash.GetHashAndReset());
        var relativePath = GetRelativePath(sha256);
        var finalPath = Path.Combine(_root, relativePath.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(finalPath)!);

        try
        {
            File.Move(tempPath, finalPath, overwrite: false);
        }
        catch (IOException) when (File.Exists(finalPath))
        {
            File.Delete(tempPath);
        }

        return new BlobWriteResult(sha256, size, relativePath);
    }

    public async Task<BlobWriteResult> SaveBytesAsync(
        byte[] bytes,
        string? originalFileName,
        string contentType,
        CancellationToken cancellationToken = default)
    {
        await using var stream = new MemoryStream(bytes, writable: false);
        return await SaveAsync(stream, originalFileName, contentType, cancellationToken);
    }

    public Task<Stream?> OpenReadAsync(string sha256, CancellationToken cancellationToken = default)
    {
        var path = GetFullPath(sha256);
        if (!File.Exists(path))
        {
            return Task.FromResult<Stream?>(null);
        }

        return Task.FromResult<Stream?>(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, BufferSize, useAsync: true));
    }

    public string GetFullPath(string sha256)
    {
        if (sha256.Length != 64 || !sha256.All(Uri.IsHexDigit))
        {
            throw new ArgumentException("Invalid SHA-256 value.", nameof(sha256));
        }

        return Path.Combine(_root, GetRelativePath(sha256).Replace('/', Path.DirectorySeparatorChar));
    }

    public bool Exists(string sha256) => File.Exists(GetFullPath(sha256));

    private static string GetRelativePath(string sha256) => $"{sha256[..2]}/{sha256}";
}
