using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Netfds.Core.Configuration;
using Netfds.Core.Domain;
using Netfds.Infrastructure.Data;
using netfds.Models;

namespace netfds.Controllers;

[ApiController]
[Route("api/v1")]
public sealed class ApiController(NetfdsDbContext db, IOptions<NetfdsOptions> netfdsOptions) : ControllerBase
{
    [HttpGet("repos")]
    public Task<IActionResult> DefaultRepository() => GetRepositoryAsync(null);

    [HttpGet("repos/{slug}")]
    public Task<IActionResult> Repository(string slug) => GetRepositoryAsync(slug);

    [HttpGet("apps")]
    public Task<IActionResult> DefaultApps(string? q, string? category, int page = 1, int pageSize = 24)
        => GetAppsAsync(null, q, category, page, pageSize);

    [HttpGet("repos/{slug}/apps")]
    public Task<IActionResult> Apps(string slug, string? q, string? category, int page = 1, int pageSize = 24)
        => GetAppsAsync(slug, q, category, page, pageSize);

    [HttpGet("apps/{package}")]
    public Task<IActionResult> DefaultApp(string package) => GetAppAsync(null, package);

    [HttpGet("repos/{slug}/apps/{package}")]
    public Task<IActionResult> App(string slug, string package) => GetAppAsync(slug, package);

    [HttpGet("packages/{package}")]
    public async Task<IActionResult> WebsiteCompatiblePackage(string package)
    {
        var app = await db.Apps
            .AsNoTracking()
            .Include(x => x.Versions.Where(v => v.IsPublished))
            .Where(x => x.PackageName == package && x.IsPublished && !x.IsArchived)
            .OrderBy(x => x.Repository!.IsDefault ? 0 : 1)
            .FirstOrDefaultAsync();
        if (app is null)
        {
            return NotFound();
        }

        var versions = app.Versions.OrderByDescending(x => x.VersionCode).ToList();
        return Ok(new
        {
            packageName = app.PackageName,
            suggestedVersionCode = versions.FirstOrDefault()?.VersionCode,
            packages = versions.Select(x => new
            {
                versionName = x.VersionName,
                versionCode = x.VersionCode,
                size = x.Size,
                added = x.Added,
            }),
        });
    }

    private async Task<IActionResult> GetRepositoryAsync(string? slug)
    {
        var repository = await FindRepositoryAsync(slug);
        if (repository is null)
        {
            return NotFound();
        }

        var fingerprint = await db.SigningKeys.AsNoTracking()
            .Where(x => x.RepositoryId == repository.Id && x.IsActive)
            .Select(x => x.CertificateSha256)
            .FirstOrDefaultAsync();

        return Ok(new
        {
            slug = repository.Slug,
            name = LocalizedText.Resolve(repository.NameJson, netfdsOptions.Value.DefaultLocale) ?? repository.DefaultName,
            names = LocalizedText.Deserialize(repository.NameJson),
            description = LocalizedText.Resolve(repository.DescriptionJson, netfdsOptions.Value.DefaultLocale),
            descriptions = LocalizedText.Deserialize(repository.DescriptionJson),
            address = RepoPresentation.Address(repository, netfdsOptions.Value),
            webBaseUrl = repository.WebBaseUrl ?? netfdsOptions.Value.PublicBaseUrl.TrimEnd('/'),
            fingerprint,
            appCount = await db.Apps.CountAsync(x => x.RepositoryId == repository.Id && x.IsPublished && !x.IsArchived),
            categories = repository.Categories.OrderBy(x => x.Key).Select(x => x.Key),
        });
    }

    private async Task<IActionResult> GetAppsAsync(string? slug, string? q, string? category, int page, int pageSize)
    {
        var repository = await FindRepositoryAsync(slug);
        if (repository is null)
        {
            return NotFound();
        }

        page = Math.Max(1, page);
        pageSize = Math.Clamp(pageSize, 1, 100);
        var query = db.Apps.AsNoTracking()
            .Where(x => x.RepositoryId == repository.Id && x.IsPublished && !x.IsArchived);

        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = $"%{q.Trim()}%";
            query = query.Where(x => EF.Functions.Like(x.DefaultName, term) || EF.Functions.Like(x.PackageName, term));
        }

        if (!string.IsNullOrWhiteSpace(category))
        {
            query = query.Where(x => x.CategoryLinks.Any(c => c.CategoryKey == category));
        }

        var total = await query.CountAsync();
        var apps = await query.OrderBy(x => x.DefaultName)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return Ok(new
        {
            total,
            page,
            pageSize,
            apps = apps.Select(ToSummary),
        });
    }

    private async Task<IActionResult> GetAppAsync(string? slug, string package)
    {
        var repository = await FindRepositoryAsync(slug);
        if (repository is null)
        {
            return NotFound();
        }

        var app = await db.Apps.AsNoTracking()
            .Include(x => x.CategoryLinks)
            .Include(x => x.Versions.Where(v => v.IsPublished))
            .Include(x => x.Screenshots)
            .SingleOrDefaultAsync(x => x.RepositoryId == repository.Id && x.PackageName == package && x.IsPublished && !x.IsArchived);
        if (app is null)
        {
            return NotFound();
        }

        var address = RepoPresentation.Address(repository, netfdsOptions.Value);
        return Ok(new
        {
            packageName = app.PackageName,
            name = LocalizedText.Resolve(app.NameJson, netfdsOptions.Value.DefaultLocale) ?? app.DefaultName,
            names = LocalizedText.Deserialize(app.NameJson),
            summary = LocalizedText.Resolve(app.SummaryJson, netfdsOptions.Value.DefaultLocale),
            descriptions = LocalizedText.Deserialize(app.DescriptionJson),
            license = app.License,
            sourceCode = app.SourceCode,
            issueTracker = app.IssueTracker,
            changelog = app.Changelog,
            webSite = app.WebSite,
            iconUrl = app.IconBlobId is null ? null : $"/media/{app.IconBlobId}",
            categories = app.CategoryLinks.Select(x => x.CategoryKey).OrderBy(x => x).ToList(),
            preferredSigner = app.PreferredSigner,
            added = app.Added,
            lastUpdated = app.LastUpdated,
            screenshots = app.Screenshots.OrderBy(x => x.SortOrder).Select(x => new { url = $"/media/{x.BlobId}", x.FormFactor, x.Locale }),
            versions = app.Versions.OrderByDescending(x => x.VersionCode).Select(x => new
            {
                versionName = x.VersionName,
                versionCode = x.VersionCode,
                size = x.Size,
                sha256 = x.Sha256,
                added = x.Added,
                minSdk = x.MinSdk,
                targetSdk = x.TargetSdk,
                signers = JsonValue.DeserializeList(x.SignerSha256Json),
                downloadUrl = $"{address}/{x.FileName}",
            }),
        });
    }

    private async Task<Repository?> FindRepositoryAsync(string? slug)
    {
        if (string.IsNullOrWhiteSpace(slug))
        {
            return await db.Repositories.AsNoTracking()
                .Include(x => x.Categories)
                .FirstOrDefaultAsync(x => x.IsDefault && x.IsEnabled);
        }

        var normalized = slug.ToLowerInvariant();
        return await db.Repositories.AsNoTracking()
            .Include(x => x.Categories)
            .FirstOrDefaultAsync(x => x.SlugNormalized == normalized && x.IsEnabled);
    }

    private static object ToSummary(App app)
    {
        return new
        {
            packageName = app.PackageName,
            name = LocalizedText.Resolve(app.NameJson, "en-US") ?? app.DefaultName,
            summary = LocalizedText.Resolve(app.SummaryJson, "en-US"),
            iconUrl = app.IconBlobId is null ? null : $"/media/{app.IconBlobId}",
            lastUpdated = app.LastUpdated,
        };
    }
}
