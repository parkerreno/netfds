using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Netfds.Core.Abstractions;
using Netfds.Infrastructure.Data;

namespace netfds.Controllers;

[Route("media")]
public sealed class MediaController(NetfdsDbContext db, IBlobStore blobs) : Controller
{
    [HttpGet("{sha256}")]
    [HttpHead("{sha256}")]
    public async Task<IActionResult> Get(string sha256)
    {
        var blob = await db.Blobs.AsNoTracking().SingleOrDefaultAsync(x => x.Sha256 == sha256);
        if (blob is null)
        {
            return NotFound();
        }

        var stream = await blobs.OpenReadAsync(sha256);
        if (stream is null)
        {
            return NotFound();
        }

        Response.Headers.CacheControl = "public, max-age=31536000, immutable";
        return File(stream, blob.ContentType, enableRangeProcessing: true);
    }
}
