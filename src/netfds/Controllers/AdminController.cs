using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Netfds.Auth;
using Netfds.Core.Abstractions;
using Netfds.Core.Configuration;
using Netfds.Core.Domain;
using Netfds.Core.Models;
using Netfds.Infrastructure.Data;
using netfds.Models;
using System.Text.Json;

namespace netfds.Controllers;

[Authorize(Policy = AdminAuthentication.AdminPolicy)]
[Route("admin")]
public sealed class AdminController(
    NetfdsDbContext db,
    IRepositoryPublisher publisher,
    IApkImportService importer,
    IBlobService blobs,
    ISigningKeyService signingKeys,
    IAdminAudit audit,
    IJobQueue jobs,
    IOptions<NetfdsOptions> netfdsOptions,
    IOptions<AuthOptions> authOptions,
    ILogger<AdminController> logger) : Controller
{
    private AuthOptions Auth => authOptions.Value;

    [AllowAnonymous]
    [HttpGet("login")]
    public IActionResult Login()
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectToAction(nameof(Index));
        }

        if (UseOidc)
        {
            return Challenge(new AuthenticationProperties { RedirectUri = "/admin" });
        }

        return View(new LoginViewModel());
    }

    [AllowAnonymous]
    [HttpPost("login")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginViewModel model)
    {
        if (UseOidc)
        {
            return Challenge(new AuthenticationProperties { RedirectUri = "/admin" });
        }

        if (!PasswordVerifier.Verify(Auth, model.Username, model.Password))
        {
            ModelState.AddModelError(string.Empty, "Invalid username or password.");
            return View(model);
        }

        var principal = AdminAuthentication.CreateLocalPrincipal(model.Username, Auth);
        await HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            principal,
            new AuthenticationProperties { IsPersistent = true });

        await UpsertAdminUserAsync($"local:{model.Username}", model.Username);
        logger.LogInformation("Admin {Username} signed in", model.Username);
        var redirect = !string.IsNullOrWhiteSpace(model.ReturnUrl) && Url.IsLocalUrl(model.ReturnUrl)
            ? model.ReturnUrl
            : "/admin";
        return LocalRedirect(redirect);
    }

    [HttpPost("logout")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        var authentication = await HttpContext.AuthenticateAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        if (UseOidc && !string.IsNullOrWhiteSpace(Auth.Oidc.LogoutUrl))
        {
            var target = Auth.Oidc.LogoutUrl.Trim();
            var idToken = authentication.Properties?.GetTokenValue("id_token");
            if (!string.IsNullOrWhiteSpace(idToken))
            {
                target = AppendQueryParameter(target, "id_token_hint", idToken);
            }

            var redirect = Url.Action("Index", "Home", null, Request.Scheme) ?? "/";
            target = AppendQueryParameter(target, "post_logout_redirect_uri", redirect);
            if (!string.IsNullOrWhiteSpace(Auth.Oidc.ClientId))
            {
                target = AppendQueryParameter(target, "client_id", Auth.Oidc.ClientId);
            }

            return Redirect(target);
        }

        return Redirect("/");
    }

    [AllowAnonymous]
    [HttpGet("denied")]
    public IActionResult Denied() => View();

    [HttpGet("")]
    public async Task<IActionResult> Index()
    {
        var repository = await DefaultRepositoryAsync();
        if (repository is null)
        {
            return View(new AdminDashboardViewModel());
        }

        var appQuery = db.Apps.AsNoTracking().Where(x => x.RepositoryId == repository.Id);
        // SQLite cannot ORDER BY DateTimeOffset; order this small dashboard list in memory.
        var recentApps = (await appQuery.ToListAsync())
            .OrderByDescending(x => x.UpdatedAt)
            .Take(8)
            .ToList();
        return View(new AdminDashboardViewModel
        {
            Repository = repository,
            Address = RepoPresentation.Address(repository, netfdsOptions.Value),
            Fingerprint = await db.SigningKeys.AsNoTracking()
                .Where(x => x.RepositoryId == repository.Id && x.IsActive)
                .Select(x => x.CertificateSha256)
                .FirstOrDefaultAsync(),
            AppCount = await appQuery.CountAsync(),
            PublishedAppCount = await appQuery.CountAsync(x => x.IsPublished),
            VersionCount = await db.AppVersions.CountAsync(x => x.App!.RepositoryId == repository.Id),
            DraftVersionCount = await db.AppVersions.CountAsync(x => x.App!.RepositoryId == repository.Id && x.IsDraft),
            SourceCount = await db.ImportSources.CountAsync(x => x.RepositoryId == repository.Id),
            RecentApps = recentApps,
            LastSnapshot = await db.RepositorySnapshots
                .AsNoTracking()
                .Where(x => x.RepositoryId == repository.Id)
                .OrderByDescending(x => x.Timestamp)
                .FirstOrDefaultAsync(),
        });
    }

    [HttpGet("apps")]
    public async Task<IActionResult> Apps(string? q)
    {
        var repository = await DefaultRepositoryAsync();
        if (repository is null)
        {
            return View(new AdminAppsViewModel { Query = q });
        }

        var query = db.Apps.AsNoTracking().Where(x => x.RepositoryId == repository.Id);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var term = $"%{q.Trim()}%";
            query = query.Where(x => EF.Functions.Like(x.DefaultName, term) || EF.Functions.Like(x.PackageName, term));
        }

        var apps = await query
            .OrderBy(x => x.DefaultName)
            .Select(x => new AdminAppRow
            {
                Id = x.Id,
                Name = x.DefaultName,
                PackageName = x.PackageName,
                IconBlobId = x.IconBlobId,
                IsPublished = x.IsPublished,
                UpdatedAt = x.UpdatedAt,
                VersionCount = x.Versions.Count,
                PublishedVersionCount = x.Versions.Count(v => v.IsPublished),
                SourceCount = db.ImportSources.Count(s => s.AppId == x.Id || s.Id == x.ImportSourceId),
            })
            .ToListAsync();

        return View(new AdminAppsViewModel { Query = q, Apps = apps });
    }

    [HttpGet("apps/{id:guid}")]
    public async Task<IActionResult> App(Guid id)
    {
        var repository = await DefaultRepositoryAsync();
        if (repository is null)
        {
            return NotFound();
        }

        var app = await db.Apps
            .Include(x => x.Versions)
            .Include(x => x.Screenshots)
            .Include(x => x.CategoryLinks)
            .SingleOrDefaultAsync(x => x.Id == id && x.RepositoryId == repository.Id);
        if (app is null)
        {
            return NotFound();
        }

        var sources = await db.ImportSources.AsNoTracking()
            .Where(x => x.RepositoryId == repository.Id && (x.AppId == app.Id || x.Id == app.ImportSourceId))
            .OrderBy(x => x.Name)
            .ToListAsync();

        return View(ToEditModel(app, repository, sources));
    }

    [HttpPost("apps/{id:guid}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveApp(
        Guid id,
        AppEditViewModel model,
        IFormFile? icon,
        IFormFile? featureGraphic,
        List<IFormFile>? screenshots)
    {
        var app = await db.Apps
            .Include(x => x.Versions)
            .Include(x => x.Screenshots)
            .Include(x => x.CategoryLinks)
            .SingleOrDefaultAsync(x => x.Id == id);
        if (app is null)
        {
            return NotFound();
        }

        var locale = netfdsOptions.Value.DefaultLocale;
        app.DefaultName = string.IsNullOrWhiteSpace(model.Name) ? app.PackageName : model.Name.Trim();
        app.NameJson = SetLocalized(app.NameJson, locale, app.DefaultName);
        app.SummaryJson = SetLocalized(app.SummaryJson, locale, model.Summary?.Trim() ?? string.Empty);
        app.DescriptionJson = SetLocalized(app.DescriptionJson, locale, model.Description?.Trim() ?? string.Empty);
        app.License = NullIfEmpty(model.License);
        app.SourceCode = NullIfEmpty(model.SourceCode);
        app.IssueTracker = NullIfEmpty(model.IssueTracker);
        app.Changelog = NullIfEmpty(model.Changelog);
        app.WebSite = NullIfEmpty(model.WebSite);
        app.AuthorName = NullIfEmpty(model.AuthorName);
        app.AuthorEmail = NullIfEmpty(model.AuthorEmail);
        app.AuthorWebSite = NullIfEmpty(model.AuthorWebSite);
        app.DonateJson = JsonValue.SerializeList(
            (model.Donate ?? string.Empty).Split(['\r', '\n', ','], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
        app.CategoriesJson = JsonValue.SerializeList(ParseCategories(model.Categories));
        app.PreferredSigner = NullIfEmpty(model.PreferredSigner);
        app.IsPublished = model.IsPublished;
        app.UpdatedAt = DateTimeOffset.UtcNow;

        app.CategoryLinks.Clear();
        foreach (var category in ParseCategories(model.Categories))
        {
            app.CategoryLinks.Add(new AppCategory { AppId = app.Id, CategoryKey = category });
        }

        if (icon is { Length: > 0 })
        {
            await using var stream = icon.OpenReadStream();
            var blob = await blobs.SaveAsync(stream, icon.FileName, string.IsNullOrWhiteSpace(icon.ContentType) ? "image/png" : icon.ContentType);
            app.IconBlobId = blob.Sha256;
        }

        if (featureGraphic is { Length: > 0 })
        {
            await using var stream = featureGraphic.OpenReadStream();
            var blob = await blobs.SaveAsync(stream, featureGraphic.FileName, string.IsNullOrWhiteSpace(featureGraphic.ContentType) ? "image/png" : featureGraphic.ContentType);
            app.FeatureGraphicBlobId = blob.Sha256;
        }

        if (screenshots is { Count: > 0 })
        {
            var sort = app.Screenshots.Count == 0 ? 1 : app.Screenshots.Max(x => x.SortOrder) + 1;
            foreach (var screenshot in screenshots.Where(x => x.Length > 0))
            {
                await using var stream = screenshot.OpenReadStream();
                var blob = await blobs.SaveAsync(stream, screenshot.FileName, string.IsNullOrWhiteSpace(screenshot.ContentType) ? "image/png" : screenshot.ContentType);
                app.Screenshots.Add(new AppScreenshot
                {
                    AppId = app.Id,
                    FormFactor = "phone",
                    Locale = netfdsOptions.Value.DefaultLocale,
                    SortOrder = sort++,
                    BlobId = blob.Sha256,
                });
            }
        }

        await db.SaveChangesAsync();
        await audit.RecordAsync("app.save", $"Saved {app.PackageName}", "App", app.Id.ToString());
        if (app.IsPublished)
        {
            await publisher.PublishAsync(app.RepositoryId, "admin-edit");
        }

        TempData["Message"] = "App saved.";
        return RedirectToAction(nameof(App), new { id });
    }

    [HttpPost("apps/{id:guid}/delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteApp(Guid id)
    {
        var app = await db.Apps.SingleOrDefaultAsync(x => x.Id == id);
        if (app is null)
        {
            return NotFound();
        }

        var name = app.DefaultName;
        db.Apps.Remove(app);
        await db.SaveChangesAsync();
        await audit.RecordAsync("app.delete", $"Deleted {app.PackageName}", "App", id.ToString());
        await publisher.PublishAsync(app.RepositoryId, "admin-delete-app");
        TempData["Message"] = $"Deleted {name}.";
        return RedirectToAction(nameof(Apps));
    }

    [HttpGet("upload")]
    public IActionResult Upload()
    {
        return View(new UploadViewModel { PublishImmediately = true });
    }

    [HttpPost("upload")]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(210_000_000)]
    public async Task<IActionResult> Upload(UploadViewModel model, IFormFile? apk)
    {
        if (apk is null || apk.Length == 0)
        {
            ModelState.AddModelError(string.Empty, "Choose an APK file.");
            return View(model);
        }

        if (apk.Length > netfdsOptions.Value.MaxUploadBytes)
        {
            ModelState.AddModelError(string.Empty, $"APK is larger than the configured limit of {netfdsOptions.Value.MaxUploadBytes} bytes.");
            return View(model);
        }

        var repository = await DefaultRepositoryAsync();
        if (repository is null)
        {
            return NotFound();
        }

        await using var stream = apk.OpenReadStream();
        var result = await importer.ImportAsync(
            repository.Id,
            stream,
            apk.FileName,
            publishImmediately: model.PublishImmediately);
        await audit.RecordAsync("apk.import", $"Imported {result.PackageName} ({result.VersionCode})", "AppVersion", result.VersionId.ToString());

        TempData["Message"] = $"Imported {result.PackageName} ({result.VersionCode})." +
                              (result.Warnings.Count == 0 ? string.Empty : " " + string.Join(" ", result.Warnings));
        return RedirectToAction(nameof(App), new { id = result.AppId });
    }

    [HttpPost("publish")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Publish(Guid repositoryId)
    {
        await publisher.PublishAsync(repositoryId, "admin");
        await audit.RecordAsync("repo.publish", "Repository published", "Repository", repositoryId.ToString());
        TempData["Message"] = "Repository published.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet("signing")]
    public async Task<IActionResult> Signing()
    {
        var repository = await DefaultRepositoryAsync();
        if (repository is null)
        {
            return NotFound();
        }

        var key = await db.SigningKeys.AsNoTracking()
            .FirstOrDefaultAsync(x => x.RepositoryId == repository.Id && x.IsActive);
        return View(new SigningViewModel
        {
            RepositoryId = repository.Id,
            RepositoryName = LocalizedText.Resolve(repository.NameJson, netfdsOptions.Value.DefaultLocale) ?? repository.DefaultName,
            Fingerprint = key?.CertificateSha256,
            Subject = key?.Subject,
            CreatedAt = key?.CreatedAt,
        });
    }

    [HttpPost("signing/export")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ExportKey(Guid id, string password)
    {
        var key = await db.SigningKeys.AsNoTracking()
            .FirstOrDefaultAsync(x => x.RepositoryId == id && x.IsActive);
        if (key is null)
        {
            return NotFound();
        }

        var bytes = await signingKeys.ExportPfxAsync(key, password);
        return File(bytes, "application/x-pkcs12", $"netfds-{id:N}.pfx");
    }

    [HttpPost("signing/import")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ImportKey(Guid id, IFormFile? pfx, string password, string? alias)
    {
        if (pfx is not { Length: > 0 })
        {
            TempData["Message"] = "Choose a PKCS#12 file.";
            return RedirectToAction(nameof(Signing));
        }

        await using var stream = pfx.OpenReadStream();
        await signingKeys.ImportPkcs12Async(id, stream, password, string.IsNullOrWhiteSpace(alias) ? "NETFDS" : alias);
        await audit.RecordAsync("signing.import", "Signing key imported", "Repository", id.ToString());
        await publisher.PublishAsync(id, "admin-signing-key");
        TempData["Message"] = "Signing key imported and repository republished.";
        return RedirectToAction(nameof(Signing));
    }

    [HttpPost("signing/generate")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> GenerateKey(Guid id, string? confirmedFingerprint)
    {
        var repository = await db.Repositories.SingleOrDefaultAsync(x => x.Id == id);
        if (repository is null)
        {
            return NotFound();
        }

        var current = await db.SigningKeys.AsNoTracking()
            .FirstOrDefaultAsync(x => x.RepositoryId == id && x.IsActive);
        if (current is not null &&
            !string.Equals(current.CertificateSha256, confirmedFingerprint, StringComparison.Ordinal))
        {
            TempData["Message"] = "Download a backup of the current signing key before generating a new one.";
            return RedirectToAction(nameof(Signing));
        }

        await signingKeys.GenerateAsync(id, $"CN={repository.DefaultName.Replace(",", " ")}, O=netfds");
        await publisher.PublishAsync(id, "admin-signing-key");
        TempData["Message"] = "New signing key generated and repository republished.";
        return RedirectToAction(nameof(Signing));
    }

    [HttpGet("repo/{id:guid?}")]
    public async Task<IActionResult> Repo(Guid? id)
    {
        var query = db.Repositories
            .AsNoTracking()
            .Include(x => x.Mirrors)
            .AsQueryable();
        var repository = id is null
            ? await query.SingleOrDefaultAsync(x => x.IsDefault && x.IsEnabled)
            : await query.SingleOrDefaultAsync(x => x.Id == id);
        if (repository is null)
        {
            return NotFound();
        }

        return View(new RepositoryEditViewModel
        {
            Id = repository.Id,
            Slug = repository.Slug,
            Name = LocalizedText.Resolve(repository.NameJson, netfdsOptions.Value.DefaultLocale) ?? repository.DefaultName,
            Description = LocalizedText.Resolve(repository.DescriptionJson, netfdsOptions.Value.DefaultLocale) ?? string.Empty,
            Address = repository.Address,
            WebBaseUrl = repository.WebBaseUrl,
            IconBlobId = repository.IconBlobId,
            Fingerprint = await db.SigningKeys.AsNoTracking()
                .Where(x => x.RepositoryId == repository.Id && x.IsActive)
                .Select(x => x.CertificateSha256)
                .FirstOrDefaultAsync(),
            Mirrors = repository.Mirrors.OrderBy(x => x.Url).ToList(),
        });
    }

    [HttpPost("repo/{id:guid}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveRepo(Guid id, RepositoryEditViewModel model, IFormFile? icon)
    {
        var repository = await db.Repositories.SingleOrDefaultAsync(x => x.Id == id);
        if (repository is null)
        {
            return NotFound();
        }

        var locale = netfdsOptions.Value.DefaultLocale;
        repository.DefaultName = string.IsNullOrWhiteSpace(model.Name) ? repository.DefaultName : model.Name.Trim();
        repository.NameJson = SetLocalized(repository.NameJson, locale, repository.DefaultName);
        repository.DescriptionJson = SetLocalized(repository.DescriptionJson, locale, model.Description?.Trim() ?? string.Empty);
        repository.Address = NullIfEmpty(model.Address);
        repository.WebBaseUrl = NullIfEmpty(model.WebBaseUrl);
        repository.UpdatedAt = DateTimeOffset.UtcNow;

        if (icon is { Length: > 0 })
        {
            await using var stream = icon.OpenReadStream();
            var blob = await blobs.SaveAsync(stream, icon.FileName, string.IsNullOrWhiteSpace(icon.ContentType) ? "image/png" : icon.ContentType);
            repository.IconBlobId = blob.Sha256;
        }

        await db.SaveChangesAsync();
        await audit.RecordAsync("repo.save", "Repository settings saved", "Repository", repository.Id.ToString());
        await publisher.PublishAsync(repository.Id, "admin-repo");
        TempData["Message"] = "Repository settings saved.";
        return RedirectToAction(nameof(Index));
    }

    [HttpGet("audit")]
    public async Task<IActionResult> Audit()
    {
        var entries = await db.AuditEntries.AsNoTracking().Take(200).ToListAsync();
        return View(new AuditViewModel
        {
            Entries = entries.OrderByDescending(x => x.CreatedAt).Take(100).ToList(),
        });
    }

    [HttpGet("jobs")]
    public async Task<IActionResult> Jobs(Guid? sourceId)
    {
        ImportSource? sourceFilter = null;
        var query = db.BackgroundJobs.AsNoTracking();
        if (sourceId is { } id)
        {
            sourceFilter = await db.ImportSources.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id);
            if (sourceFilter is null)
            {
                return NotFound();
            }

            var marker = $"\"sourceId\":\"{id:D}\"";
            query = query.Where(x => x.PayloadJson.Contains(marker));
        }

        var jobs = await query
            .OrderByDescending(x => x.UpdatedAtMs)
            .Take(100)
            .ToListAsync();
        var sourceIds = jobs
            .Select(SourceIdFromPayload)
            .Where(x => x is not null)
            .Select(x => x!.Value)
            .Distinct()
            .ToList();
        var sourceNames = await db.ImportSources.AsNoTracking()
            .Where(x => sourceIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.Name);

        return View(new JobsViewModel
        {
            SourceFilter = sourceFilter?.Id,
            SourceFilterName = sourceFilter?.Name,
            Jobs = jobs.Select(job =>
            {
                var jobSourceId = SourceIdFromPayload(job);
                return new AdminJobRow
                {
                    Id = job.Id,
                    Type = job.Type,
                    Status = job.Status,
                    Attempts = job.Attempts,
                    MaxAttempts = job.MaxAttempts,
                    Progress = job.Progress,
                    LastError = job.LastError,
                    UpdatedAtMs = job.UpdatedAtMs,
                    SourceId = jobSourceId,
                    SourceName = jobSourceId is { } sid && sourceNames.TryGetValue(sid, out var name) ? name : null,
                };
            }).ToList(),
        });
    }

    [HttpPost("jobs/{id:guid}/delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteJob(Guid id)
    {
        var job = await db.BackgroundJobs.SingleOrDefaultAsync(x => x.Id == id);
        if (job is not null)
        {
            db.BackgroundJobs.Remove(job);
            await db.SaveChangesAsync();
            await audit.RecordAsync("job.delete", $"Deleted {job.Type} job", "BackgroundJob", id.ToString());
        }

        TempData["Message"] = "Job deleted.";
        return RedirectToAction(nameof(Jobs));
    }

    [HttpGet("sources")]
    public async Task<IActionResult> Sources(Guid? appId)
    {
        var repository = await DefaultRepositoryAsync();
        if (repository is null)
        {
            return View(new SourcesViewModel());
        }

        App? appFilter = null;
        var query = db.ImportSources.AsNoTracking().Where(x => x.RepositoryId == repository.Id);
        if (appId is not null)
        {
            appFilter = await db.Apps.AsNoTracking()
                .SingleOrDefaultAsync(x => x.Id == appId && x.RepositoryId == repository.Id);
            if (appFilter is null)
            {
                return NotFound();
            }

            query = query.Where(x => x.AppId == appId || x.Id == appFilter.ImportSourceId);
        }

        var sources = await query.OrderBy(x => x.Name).ToListAsync();
        var appIds = sources.Where(x => x.AppId is not null).Select(x => x.AppId!.Value).Distinct().ToList();
        var apps = await db.Apps.AsNoTracking()
            .Where(x => appIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id);

        return View(new SourcesViewModel
        {
            Repository = repository,
            AppFilter = appFilter?.Id,
            AppFilterName = appFilter?.DefaultName,
            Sources = sources.Select(x => ToSourceRow(x, x.AppId is { } id && apps.TryGetValue(id, out var app) ? app : null)).ToList(),
        });
    }

    [HttpGet("sources/edit/{id:guid?}")]
    public async Task<IActionResult> Source(Guid? id)
    {
        var repository = await DefaultRepositoryAsync();
        if (repository is null)
        {
            return NotFound();
        }

        var apps = await db.Apps.AsNoTracking()
            .Where(x => x.RepositoryId == repository.Id)
            .OrderBy(x => x.DefaultName)
            .ToListAsync();

        if (id is null)
        {
            return View(new SourceEditViewModel { Apps = apps, IsEnabled = true, AutoPublish = true, RepositoryId = repository.Id });
        }

        var source = await db.ImportSources.AsNoTracking().SingleOrDefaultAsync(x => x.Id == id && x.RepositoryId == repository.Id);
        if (source is null)
        {
            return NotFound();
        }

        var model = new SourceEditViewModel
        {
            Id = source.Id,
            RepositoryId = repository.Id,
            Type = source.Type,
            Name = source.Name,
            AutoPublish = source.AutoPublish,
            IsEnabled = source.IsEnabled,
            IntervalMinutes = source.IntervalMinutes,
            AppId = source.AppId,
            AppName = source.AppId is { } appId ? apps.FirstOrDefault(x => x.Id == appId)?.DefaultName : null,
            Apps = apps,
        };

        if (source.Type == ImportSourceType.MirrorRepo)
        {
            var config = System.Text.Json.JsonSerializer.Deserialize<Netfds.Core.Models.MirrorSourceConfig>(
                source.ConfigJson,
                new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)) ?? new Netfds.Core.Models.MirrorSourceConfig();
            model.Url = config.Url;
            model.Fingerprint = config.Fingerprint;
            model.Packages = string.Join(", ", config.Packages);
            model.LatestOnly = config.LatestOnly;
            model.MaxPackages = config.MaxPackages;
        }
        else
        {
            var config = System.Text.Json.JsonSerializer.Deserialize<Netfds.Core.Models.GitHubSourceConfig>(
                source.ConfigJson,
                new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web)) ?? new Netfds.Core.Models.GitHubSourceConfig();
            model.Owner = config.Owner;
            model.Repository = config.Repository;
            model.AssetPattern = config.AssetPattern;
            model.MaxAssetSizeMb = (int)Math.Max(1, Math.Ceiling(config.MaxAssetBytes / (1024d * 1024d)));
            model.IncludePrerelease = config.IncludePrerelease;
            model.TreatPrereleaseAsBeta = config.TreatPrereleaseAsBeta;
        }

        return View(model);
    }

    [HttpPost("sources")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveSource(SourceEditViewModel model)
    {
        if (model.Type == ImportSourceType.GitHubRelease &&
            (string.IsNullOrWhiteSpace(model.Owner) || string.IsNullOrWhiteSpace(model.Repository)))
        {
            ModelState.AddModelError(string.Empty, "GitHub owner and repository are required.");
        }

        if (model.Type == ImportSourceType.MirrorRepo && string.IsNullOrWhiteSpace(model.Url))
        {
            ModelState.AddModelError(string.Empty, "Remote repository URL is required.");
        }

        var repository = await DefaultRepositoryAsync();
        if (repository is null)
        {
            return NotFound();
        }

        if (!ModelState.IsValid)
        {
            model.Apps = await db.Apps.AsNoTracking().Where(x => x.RepositoryId == repository.Id).OrderBy(x => x.DefaultName).ToListAsync();
            model.AppName = model.AppId is { } appId ? model.Apps.FirstOrDefault(x => x.Id == appId)?.DefaultName : null;
            return View("Source", model);
        }

        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        ImportSource source;
        if (model.Id is null)
        {
            source = new ImportSource { RepositoryId = repository.Id };
            db.ImportSources.Add(source);
        }
        else
        {
            source = await db.ImportSources.SingleOrDefaultAsync(x => x.Id == model.Id && x.RepositoryId == repository.Id)
                     ?? throw new InvalidOperationException("Import source not found.");
        }

        source.Type = model.Type;
        if (model.Type == ImportSourceType.MirrorRepo)
        {
            source.Name = string.IsNullOrWhiteSpace(model.Name) ? model.Url!.Trim() : model.Name.Trim();
            source.ConfigJson = System.Text.Json.JsonSerializer.Serialize(new Netfds.Core.Models.MirrorSourceConfig
            {
                Url = model.Url!.Trim(),
                Fingerprint = string.IsNullOrWhiteSpace(model.Fingerprint) ? null : model.Fingerprint.Trim().ToLowerInvariant(),
                Packages = (model.Packages ?? string.Empty)
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Distinct(StringComparer.Ordinal)
                    .ToList(),
                LatestOnly = model.LatestOnly,
                MaxPackages = Math.Max(1, model.MaxPackages),
            }, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
        }
        else
        {
            source.Name = string.IsNullOrWhiteSpace(model.Name)
                ? $"{model.Owner!.Trim()}/{model.Repository!.Trim()}"
                : model.Name.Trim();
            source.ConfigJson = System.Text.Json.JsonSerializer.Serialize(new Netfds.Core.Models.GitHubSourceConfig
            {
                Owner = model.Owner!.Trim(),
                Repository = model.Repository!.Trim(),
                AssetPattern = string.IsNullOrWhiteSpace(model.AssetPattern) ? "*.apk" : model.AssetPattern.Trim(),
                MaxAssetBytes = (model.MaxAssetSizeMb > 0 ? model.MaxAssetSizeMb : 200) * 1024L * 1024L,
                IncludePrerelease = model.IncludePrerelease,
                TreatPrereleaseAsBeta = model.TreatPrereleaseAsBeta,
                AutoPublish = model.AutoPublish,
                AutoCreateApps = true,
            }, new System.Text.Json.JsonSerializerOptions(System.Text.Json.JsonSerializerDefaults.Web));
        }

        source.IntervalMinutes = Math.Max(5, model.IntervalMinutes);
        source.AutoPublish = model.AutoPublish;
        source.IsEnabled = model.IsEnabled;
        source.AppId = model.AppId;
        source.NextRunAtMs = now;
        // Configuration changes (for example enabling prereleases or beta tagging)
        // can leave the upstream release list unchanged, so force a fresh fetch.
        source.LastETag = null;
        source.LastSeenReleaseId = null;
        await db.SaveChangesAsync();

        if (source.IsEnabled)
        {
            await EnqueueSourceAsync(source);
        }

        TempData["Message"] = "Import source saved.";
        return RedirectToAction(nameof(Sources));
    }

    [HttpPost("sources/{id:guid}/run")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RunSource(Guid id)
    {
        var source = await db.ImportSources.SingleOrDefaultAsync(x => x.Id == id);
        if (source is null)
        {
            return NotFound();
        }

        source.NextRunAtMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        await db.SaveChangesAsync();
        await EnqueueSourceAsync(source, priority: 10);
        TempData["Message"] = "Import source queued.";
        return RedirectToAction(nameof(Sources));
    }

    [HttpPost("sources/{id:guid}/delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteSource(Guid id)
    {
        var source = await db.ImportSources.SingleOrDefaultAsync(x => x.Id == id);
        if (source is not null)
        {
            var name = source.Name;
            db.ImportSources.Remove(source);
            await db.SaveChangesAsync();
            await audit.RecordAsync("source.delete", $"Deleted import source {name}", "ImportSource", id.ToString());
            TempData["Message"] = $"Deleted import source {name}.";
        }

        return RedirectToAction(nameof(Sources));
    }

    [HttpPost("versions/{id:guid}/publish")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> PublishVersion(Guid id)
    {
        var version = await db.AppVersions.Include(x => x.App).SingleOrDefaultAsync(x => x.Id == id);
        if (version?.App is null)
        {
            return NotFound();
        }

        version.IsPublished = true;
        version.IsDraft = false;
        version.App.IsPublished = true;
        version.App.LastUpdated = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        await db.SaveChangesAsync();
        await publisher.PublishAsync(version.App.RepositoryId, "admin-version");
        return RedirectToAction(nameof(App), new { id = version.AppId });
    }

    [HttpPost("versions/{id:guid}/unpublish")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UnpublishVersion(Guid id)
    {
        var version = await db.AppVersions.Include(x => x.App).SingleOrDefaultAsync(x => x.Id == id);
        if (version?.App is null)
        {
            return NotFound();
        }

        version.IsPublished = false;
        await db.SaveChangesAsync();
        await publisher.PublishAsync(version.App.RepositoryId, "admin-version");
        return RedirectToAction(nameof(App), new { id = version.AppId });
    }

    [HttpPost("versions/{id:guid}/delete")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteVersion(Guid id)
    {
        var version = await db.AppVersions.Include(x => x.App).SingleOrDefaultAsync(x => x.Id == id);
        if (version?.App is null)
        {
            return NotFound();
        }

        var app = version.App;
        var label = $"{version.VersionName} ({version.VersionCode})";
        db.AppVersions.Remove(version);
        if (version.IsPublished)
        {
            var hasPublishedVersions = await db.AppVersions
                .AnyAsync(x => x.AppId == app.Id && x.Id != id && x.IsPublished);
            if (!hasPublishedVersions)
            {
                app.IsPublished = false;
            }

            app.LastUpdated = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        }

        await db.SaveChangesAsync();
        await audit.RecordAsync("version.delete", $"Deleted {app.PackageName} {label}", "AppVersion", id.ToString());
        await publisher.PublishAsync(app.RepositoryId, "admin-delete-version");
        TempData["Message"] = $"Deleted version {label}.";
        return RedirectToAction(nameof(App), new { id = app.Id });
    }

    private Task EnqueueSourceAsync(ImportSource source, int priority = 0)
    {
        return source.Type == ImportSourceType.MirrorRepo
            ? jobs.EnqueueAsync(
                Netfds.Infrastructure.Import.MirrorSourceJobHandler.JobType,
                new Netfds.Infrastructure.Import.MirrorSourcePayload(source.Id),
                coalescingKey: $"mirror:{source.Id}",
                priority: priority)
            : jobs.EnqueueAsync(
                Netfds.Infrastructure.Import.GitHubSourceJobHandler.JobType,
                new Netfds.Infrastructure.Import.GitHubSourcePayload(source.Id),
                coalescingKey: $"github:{source.Id}",
                priority: priority);
    }

    private bool UseOidc =>
        !Auth.Mode.Equals("Password", StringComparison.OrdinalIgnoreCase) &&
        !string.IsNullOrWhiteSpace(Auth.Oidc.Authority) &&
        !string.IsNullOrWhiteSpace(Auth.Oidc.ClientId);

    private async Task<Repository?> DefaultRepositoryAsync()
    {
        return await db.Repositories
            .Include(x => x.Categories)
            .FirstOrDefaultAsync(x => x.IsDefault && x.IsEnabled);
    }

    private async Task UpsertAdminUserAsync(string subject, string username)
    {
        var user = await db.AdminUsers.SingleOrDefaultAsync(x => x.Subject == subject);
        if (user is null)
        {
            user = new AdminUser { Subject = subject };
            db.AdminUsers.Add(user);
        }

        user.DisplayName ??= username;
        user.LastLoginAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync();
    }

    private static AppEditViewModel ToEditModel(App app, Repository repository, IReadOnlyList<ImportSource> sources)
    {
        return new AppEditViewModel
        {
            Id = app.Id,
            RepositoryId = repository.Id,
            PackageName = app.PackageName,
            IconBlobId = app.IconBlobId,
            Name = app.DefaultName,
            Summary = LocalizedText.Resolve(app.SummaryJson, "en-US") ?? string.Empty,
            Description = LocalizedText.Resolve(app.DescriptionJson, "en-US") ?? string.Empty,
            License = app.License,
            SourceCode = app.SourceCode,
            IssueTracker = app.IssueTracker,
            Changelog = app.Changelog,
            WebSite = app.WebSite,
            AuthorName = app.AuthorName,
            AuthorEmail = app.AuthorEmail,
            AuthorWebSite = app.AuthorWebSite,
            Donate = string.Join('\n', JsonValue.DeserializeList(app.DonateJson)),
            Categories = string.Join(", ", app.CategoryLinks.Select(x => x.CategoryKey)),
            PreferredSigner = app.PreferredSigner,
            IsPublished = app.IsPublished,
            Versions = app.Versions.OrderByDescending(x => x.VersionCode).ToList(),
            AvailableCategories = repository.Categories.OrderBy(x => x.Key).ToList(),
            ImportSources = sources,
        };
    }

    private static AdminSourceRow ToSourceRow(ImportSource source, App? app)
    {
        string? upstreamLabel = null;
        string? upstreamUrl = null;
        if (source.Type == ImportSourceType.MirrorRepo)
        {
            var config = Deserialize<MirrorSourceConfig>(source.ConfigJson);
            if (!string.IsNullOrWhiteSpace(config?.Url))
            {
                upstreamUrl = config.Url;
                upstreamLabel = Uri.TryCreate(config.Url, UriKind.Absolute, out var uri) ? uri.Host : "Remote repository";
            }
        }
        else
        {
            var config = Deserialize<GitHubSourceConfig>(source.ConfigJson);
            if (!string.IsNullOrWhiteSpace(config?.Owner) && !string.IsNullOrWhiteSpace(config.Repository))
            {
                upstreamLabel = $"{config.Owner}/{config.Repository}";
                upstreamUrl = $"https://github.com/{config.Owner}/{config.Repository}";
            }
        }

        return new AdminSourceRow
        {
            Id = source.Id,
            Name = source.Name,
            Type = source.Type,
            IntervalMinutes = source.IntervalMinutes,
            LastRunAt = source.LastRunAt,
            IsEnabled = source.IsEnabled,
            AppId = source.AppId,
            AppName = app?.DefaultName,
            AppPackageName = app?.PackageName,
            UpstreamLabel = upstreamLabel,
            UpstreamUrl = upstreamUrl,
        };
    }

    private Guid? SourceIdFromPayload(BackgroundJob job)
    {
        if (!string.Equals(job.Type, Netfds.Infrastructure.Import.GitHubSourceJobHandler.JobType, StringComparison.Ordinal) &&
            !string.Equals(job.Type, Netfds.Infrastructure.Import.MirrorSourceJobHandler.JobType, StringComparison.Ordinal))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(job.PayloadJson);
            if (document.RootElement.TryGetProperty("sourceId", out var property) && property.TryGetGuid(out var id))
            {
                return id;
            }
        }
        catch (JsonException ex)
        {
            logger.LogWarning(ex, "Could not parse the source id from the payload of job {JobId} ({JobType}).", job.Id, job.Type);
        }

        return null;
    }

    private static T? Deserialize<T>(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<T>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        }
        catch (JsonException)
        {
            return default;
        }
    }

    private static string AppendQueryParameter(string url, string name, string value)
    {
        if (url.Contains($"{name}=", StringComparison.OrdinalIgnoreCase))
        {
            return url;
        }

        var separator = url.Contains('?') ? '&' : '?';
        return $"{url}{separator}{name}={Uri.EscapeDataString(value)}";
    }

    private static string SetLocalized(string? json, string locale, string value)
    {
        var values = LocalizedText.Deserialize(json);
        values[locale] = value;
        return LocalizedText.Serialize(values);
    }

    private static IReadOnlyList<string> ParseCategories(string? value)
    {
        return (value ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.Ordinal)
            .ToList();
    }

    private static string? NullIfEmpty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
