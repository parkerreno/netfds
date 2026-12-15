using System.Diagnostics;
using System.Text.RegularExpressions;
using Ganss.Xss;
using Markdig;
using Microsoft.AspNetCore.Html;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Netfds.Core.Configuration;
using Netfds.Core.Domain;
using Netfds.Infrastructure.Data;
using netfds.Models;
using QRCoder;

namespace netfds.Controllers;

public class HomeController(NetfdsDbContext db, IOptions<NetfdsOptions> netfdsOptions) : Controller
{
    public async Task<IActionResult> Index()
    {
        var options = netfdsOptions.Value;
        var repository = await DefaultRepositoryAsync();
        if (repository is null)
        {
            return View(new HomeViewModel());
        }

        var apps = await db.Apps
            .AsNoTracking()
            .Where(x => x.RepositoryId == repository.Id && x.IsPublished && !x.IsArchived)
            .OrderByDescending(x => x.LastUpdated)
            .Take(12)
            .ToListAsync();

        var fingerprint = await ActiveFingerprintAsync(repository.Id);
        return View(new HomeViewModel
        {
            Repository = repository,
            Address = RepoPresentation.Address(repository, options),
            Fingerprint = fingerprint,
            LatestApps = apps,
            Categories = repository.Categories.OrderBy(x => x.Key).ToList(),
            AppCount = await db.Apps.CountAsync(x => x.RepositoryId == repository.Id && x.IsPublished && !x.IsArchived),
        });
    }

    public async Task<IActionResult> Apps(string? q, string? category, int page = 1)
    {
        page = Math.Max(1, page);
        const int pageSize = 24;
        var repository = await DefaultRepositoryAsync();
        if (repository is null)
        {
            return View(new AppListViewModel());
        }

        var query = db.Apps
            .AsNoTracking()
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
        var apps = await query
            .OrderBy(x => x.DefaultName)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync();

        return View(new AppListViewModel
        {
            Repository = repository,
            Apps = apps,
            Categories = repository.Categories.OrderBy(x => x.Key).ToList(),
            Query = q,
            Category = category,
            Page = page,
            PageSize = pageSize,
            TotalCount = total,
        });
    }

    public async Task<IActionResult> Details(string id, string? locale)
    {
        var repository = await DefaultRepositoryAsync();
        if (repository is null)
        {
            return NotFound();
        }

        var app = await db.Apps
            .AsNoTracking()
            .Include(x => x.CategoryLinks)
            .Include(x => x.Versions.Where(v => v.IsPublished))
            .Include(x => x.Screenshots)
            .SingleOrDefaultAsync(x => x.RepositoryId == repository.Id && x.PackageName == id && x.IsPublished && !x.IsArchived);
        if (app is null)
        {
            return NotFound();
        }

        var requestedLocale = locale;
        if (string.IsNullOrWhiteSpace(requestedLocale))
        {
            var acceptLanguage = Request.Headers.AcceptLanguage.ToString();
            requestedLocale = acceptLanguage.Split(',')[0].Split(';')[0].Trim();
        }

        requestedLocale = string.IsNullOrWhiteSpace(requestedLocale) ? netfdsOptions.Value.DefaultLocale : requestedLocale;
        var fingerprint = await ActiveFingerprintAsync(repository.Id);
        var latest = app.Versions.OrderByDescending(x => x.VersionCode).FirstOrDefault();
        return View(new AppDetailsViewModel
        {
            Repository = repository,
            App = app,
            Versions = app.Versions.OrderByDescending(x => x.VersionCode).ToList(),
            Screenshots = app.Screenshots.OrderBy(x => x.FormFactor).ThenBy(x => x.SortOrder).ToList(),
            Locale = requestedLocale,
            Address = RepoPresentation.Address(repository, netfdsOptions.Value),
            Fingerprint = fingerprint,
            Permissions = ParsePermissionNames(latest?.PermissionsJson),
            NativeCodes = JsonValue.DeserializeList(latest?.NativeCodesJson),
        });
    }

    public async Task<IActionResult> AddRepo()
    {
        var repository = await DefaultRepositoryAsync();
        if (repository is null)
        {
            return View(new AddRepoViewModel());
        }

        var address = RepoPresentation.Address(repository, netfdsOptions.Value);
        var fingerprint = await ActiveFingerprintAsync(repository.Id);
        return View(new AddRepoViewModel
        {
            Repository = repository,
            Address = address,
            Fingerprint = fingerprint,
            DeepLink = fingerprint is null ? null : RepoPresentation.DeepLink(address, fingerprint),
        });
    }

    [HttpGet("/about")]
    public IActionResult About()
    {
        var noticesPath = Path.Combine(AppContext.BaseDirectory, "THIRD-PARTY-NOTICES.md");
        if (!System.IO.File.Exists(noticesPath))
        {
            return View(new AboutViewModel
            {
                NoticesHtml = new HtmlString("<p>Third-party notices are not available in this build.</p>"),
            });
        }

        var markdown = SimplifyNoticesMarkdown(System.IO.File.ReadAllText(noticesPath));
        var html = Markdown.ToHtml(markdown, new MarkdownPipelineBuilder().UseAdvancedExtensions().Build());
        var sanitizer = new HtmlSanitizer();
        sanitizer.AllowedTags.Add("table");
        sanitizer.AllowedTags.Add("thead");
        sanitizer.AllowedTags.Add("tbody");
        sanitizer.AllowedTags.Add("tr");
        sanitizer.AllowedTags.Add("th");
        sanitizer.AllowedTags.Add("td");
        return View(new AboutViewModel
        {
            NoticesHtml = new HtmlString(sanitizer.Sanitize(html)),
        });
    }

    private static string SimplifyNoticesMarkdown(string markdown)
    {
        var lines = markdown.Replace("\r\n", "\n").Split('\n');
        var output = new List<string>(lines.Length);
        for (var index = 0; index < lines.Length; index++)
        {
            var line = lines[index];
            if (!line.StartsWith('|') ||
                index + 1 >= lines.Length ||
                !lines[index + 1].StartsWith('|') ||
                !lines[index + 1].Contains("---", StringComparison.Ordinal))
            {
                output.Add(line);
                continue;
            }

            var header = SplitTableRow(line);
            var dropped = header
                .Select((value, column) => (value, column))
                .Where(x => IsDroppedNoticeColumn(x.value))
                .Select(x => x.column)
                .ToHashSet();
            if (dropped.Count == 0)
            {
                output.Add(line);
                continue;
            }

            output.Add(RebuildTableRow(line, dropped));
            output.Add(RebuildTableRow(lines[++index], dropped));
            while (index + 1 < lines.Length && lines[index + 1].StartsWith('|'))
            {
                output.Add(RebuildTableRow(lines[++index], dropped));
            }
        }

        return string.Join('\n', output);
    }

    private static bool IsDroppedNoticeColumn(string value)
    {
        var normalized = new string(value.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
        return normalized is "version" or "attribution" or "evidence" or "noticesource" or "notes";
    }

    private static List<string> SplitTableRow(string line)
    {
        var parts = Regex.Split(line, @"(?<!\\)\|");
        if (parts.Length < 2)
        {
            return [];
        }

        return parts[1..^1].Select(x => x.Trim()).ToList();
    }

    private static string RebuildTableRow(string line, HashSet<int> dropped)
    {
        var cells = SplitTableRow(line);
        var kept = cells.Where((_, index) => !dropped.Contains(index));
        return "| " + string.Join(" | ", kept) + " |";
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public async Task<IActionResult> Qr(string? slug)
    {
        Repository? repository;
        if (string.IsNullOrWhiteSpace(slug))
        {
            repository = await DefaultRepositoryAsync();
        }
        else
        {
            var normalized = slug.ToLowerInvariant();
            repository = await db.Repositories.AsNoTracking().SingleOrDefaultAsync(x => x.SlugNormalized == normalized);
        }

        if (repository is null)
        {
            return NotFound();
        }

        var fingerprint = await ActiveFingerprintAsync(repository.Id);
        if (fingerprint is null)
        {
            return NotFound();
        }

        var address = RepoPresentation.Address(repository, netfdsOptions.Value);
        var deepLink = RepoPresentation.DeepLink(address, fingerprint);
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(deepLink, QRCodeGenerator.ECCLevel.M);
        var png = new PngByteQRCode(data).GetGraphic(8);
        return File(png, "image/png");
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }

    private async Task<Repository?> DefaultRepositoryAsync()
    {
        return await db.Repositories
            .AsNoTracking()
            .Include(x => x.Categories)
            .FirstOrDefaultAsync(x => x.IsDefault && x.IsEnabled);
    }

    private async Task<string?> ActiveFingerprintAsync(Guid repositoryId)
    {
        return await db.SigningKeys
            .AsNoTracking()
            .Where(x => x.RepositoryId == repositoryId && x.IsActive)
            .Select(x => x.CertificateSha256)
            .FirstOrDefaultAsync();
    }

    private static IReadOnlyList<string> ParsePermissionNames(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        try
        {
            using var document = System.Text.Json.JsonDocument.Parse(json);
            return document.RootElement.EnumerateArray()
                .Select(x => x.TryGetProperty("name", out var name) ? name.GetString() : null)
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x!)
                .Distinct(StringComparer.Ordinal)
                .OrderBy(x => x, StringComparer.Ordinal)
                .ToList();
        }
        catch (System.Text.Json.JsonException)
        {
            return [];
        }
    }
}
