using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Netfds.Core.Abstractions;
using Netfds.Core.Configuration;
using Microsoft.Extensions.Options;
using Netfds.Infrastructure.Data;

namespace netfds.Controllers;

[Route("fdroid")]
public sealed class RepoController(
    NetfdsDbContext db,
    IRepositoryPublisher publisher) : Controller
{
    [HttpGet("repo/{**path}")]
    [HttpHead("repo/{**path}")]
    public Task<IActionResult> DefaultRepo(string? path)
    {
        return ServeAsync(null, path);
    }

    [HttpGet("{slug}/repo/{**path}")]
    [HttpHead("{slug}/repo/{**path}")]
    public Task<IActionResult> NamedRepo(string slug, string? path)
    {
        return ServeAsync(slug, path);
    }

    private async Task<IActionResult> ServeAsync(string? slug, string? path)
    {
        var query = db.Repositories.AsNoTracking().AsQueryable();
        if (string.IsNullOrWhiteSpace(slug))
        {
            query = query.Where(x => x.IsDefault);
        }
        else
        {
            var normalized = slug.ToLowerInvariant();
            query = query.Where(x => x.SlugNormalized == normalized);
        }

        var repository = await query.SingleOrDefaultAsync();
        if (repository is null)
        {
            return NotFound();
        }

        var versionDirectory = publisher.GetCurrentVersionDirectory(repository.Id);
        if (versionDirectory is null)
        {
            return NotFound();
        }

        var relative = string.IsNullOrWhiteSpace(path) ? "index-v2.json" : path.Replace('/', Path.DirectorySeparatorChar);
        var root = Path.GetFullPath(versionDirectory);
        var fullPath = Path.GetFullPath(Path.Combine(root, relative));
        if (!fullPath.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            return NotFound();
        }

        if (!System.IO.File.Exists(fullPath) || Directory.Exists(fullPath))
        {
            return NotFound();
        }

        var contentType = ContentTypeFor(fullPath);
        if (fullPath.EndsWith(".jar", StringComparison.OrdinalIgnoreCase) ||
            fullPath.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
        {
            Response.Headers.CacheControl = "no-cache";
        }
        else
        {
            Response.Headers.CacheControl = "public, max-age=31536000, immutable";
        }

        return PhysicalFile(fullPath, contentType, enableRangeProcessing: true);
    }

    private static string ContentTypeFor(string path)
    {
        if (path.EndsWith(".apk", StringComparison.OrdinalIgnoreCase)) return "application/vnd.android.package-archive";
        if (path.EndsWith(".jar", StringComparison.OrdinalIgnoreCase)) return "application/java-archive";
        if (path.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) return "application/json; charset=utf-8";
        if (path.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) return "image/png";
        if (path.EndsWith(".webp", StringComparison.OrdinalIgnoreCase)) return "image/webp";
        if (path.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase)) return "image/jpeg";
        if (path.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)) return "application/xml";
        return "application/octet-stream";
    }
}
