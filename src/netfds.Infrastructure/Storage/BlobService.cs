using Microsoft.EntityFrameworkCore;
using Netfds.Core.Abstractions;
using Netfds.Core.Domain;
using Netfds.Infrastructure.Data;

namespace Netfds.Infrastructure.Storage;

public sealed class BlobService(NetfdsDbContext db, IBlobStore store) : IBlobService
{
    public async Task<Blob> SaveAsync(
        Stream source,
        string? originalFileName,
        string contentType,
        CancellationToken cancellationToken = default)
    {
        var result = await store.SaveAsync(source, originalFileName, contentType, cancellationToken);
        var existing = await db.Blobs.FirstOrDefaultAsync(x => x.Sha256 == result.Sha256, cancellationToken);
        if (existing is not null)
        {
            return existing;
        }

        var blob = new Blob
        {
            Sha256 = result.Sha256,
            Size = result.Size,
            RelativePath = result.RelativePath,
            ContentType = contentType,
            OriginalFileName = originalFileName,
            CreatedAt = DateTimeOffset.UtcNow,
        };
        db.Blobs.Add(blob);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            db.Entry(blob).State = EntityState.Detached;
            existing = await db.Blobs.FirstOrDefaultAsync(x => x.Sha256 == result.Sha256, cancellationToken);
            if (existing is not null)
            {
                return existing;
            }

            throw;
        }

        return blob;
    }

    public Task<Blob> SaveBytesAsync(
        byte[] bytes,
        string? originalFileName,
        string contentType,
        CancellationToken cancellationToken = default)
    {
        return SaveAsync(new MemoryStream(bytes, writable: false), originalFileName, contentType, cancellationToken);
    }

    public Task<Stream?> OpenReadAsync(string sha256, CancellationToken cancellationToken = default)
    {
        return store.OpenReadAsync(sha256, cancellationToken);
    }
}
