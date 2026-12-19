using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Netfds.Core.Domain;
using Netfds.Infrastructure.Data;

namespace netfds.IntegrationTests;

public sealed class AdminPagesTests(NetfdsFactory factory) : IClassFixture<NetfdsFactory>
{
    [Fact]
    public async Task AdminPagesRenderAndDeleteFlowsWork()
    {
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        await SignInAsync(client);

        Guid appId;
        Guid versionId;
        Guid jobId;
        Guid sourceId;
        Guid importedAppId;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<NetfdsDbContext>();
            var repository = await db.Repositories.SingleAsync(x => x.IsDefault);
            var sha = new string('a', 64);
            db.Blobs.Add(new Blob
            {
                Sha256 = sha,
                Size = 1024,
                RelativePath = $"aa/{sha}",
                ContentType = "application/vnd.android.package-archive",
                OriginalFileName = "admin-test.apk",
            });
            var app = new App
            {
                RepositoryId = repository.Id,
                PackageName = "com.example.admin",
                PackageNameNormalized = "com.example.admin",
                DefaultName = "Admin test app",
                IsPublished = true,
            };
            db.Apps.Add(app);
            var version = new AppVersion
            {
                AppId = app.Id,
                VersionCode = 1,
                VersionName = "1.0",
                ApkBlobId = sha,
                FileName = "admin-test.apk",
                Sha256 = sha,
                Size = 1024,
                IsPublished = true,
                IsDraft = false,
            };
            db.AppVersions.Add(version);
            var source = new ImportSource
            {
                RepositoryId = repository.Id,
                Type = ImportSourceType.GitHubRelease,
                Name = "Example upstream",
                ConfigJson = """{"owner":"example","repository":"admin-test","assetPattern":"*.apk"}""",
                AppId = app.Id,
            };
            db.ImportSources.Add(source);
            var provenanceSource = new ImportSource
            {
                RepositoryId = repository.Id,
                Type = ImportSourceType.MirrorRepo,
                Name = "Mirror provenance",
                ConfigJson = """{"url":"https://mirror.example/fdroid/repo"}""",
            };
            db.ImportSources.Add(provenanceSource);
            var importedApp = new App
            {
                RepositoryId = repository.Id,
                PackageName = "com.example.imported",
                PackageNameNormalized = "com.example.imported",
                DefaultName = "Imported app",
                ImportSourceId = provenanceSource.Id,
                IsPublished = true,
            };
            db.Apps.Add(importedApp);
            var job = new BackgroundJob
            {
                Type = "github-release",
                Status = JobStatus.CompletedWithWarnings,
                PayloadJson = $$"""{"sourceId":"{{source.Id}}"}""",
                Progress = "Imported 0, skipped 1 (app-release.apk (218.2 MB) over the 200 MB limit).",
            };
            db.BackgroundJobs.Add(job);
            await db.SaveChangesAsync();
            appId = app.Id;
            versionId = version.Id;
            sourceId = source.Id;
            importedAppId = importedApp.Id;
            jobId = job.Id;
        }

        foreach (var path in new[] { "/admin", "/admin/apps", "/admin/upload", "/admin/sources", "/admin/jobs", "/admin/audit", "/admin/repo", "/admin/signing" })
        {
            var response = await client.GetAsync(path);
            Assert.True(response.IsSuccessStatusCode, $"{path} returned {(int)response.StatusCode}");
        }

        var appPage = await client.GetStringAsync($"/admin/apps/{appId}");
        Assert.Contains("Admin test app", appPage);
        Assert.Contains("Delete app", appPage);
        Assert.Contains("Example upstream", appPage);

        var filteredSources = await client.GetStringAsync($"/admin/sources?appId={appId}");
        Assert.Contains("Admin test app", filteredSources);
        Assert.Contains("https://github.com/example/admin-test", filteredSources);

        var sourcePage = await client.GetStringAsync($"/admin/sources/edit/{sourceId}");
        Assert.Contains("Edit import source", sourcePage);
        Assert.Contains("Open bound app", sourcePage);
        Assert.Contains("sourceType", sourcePage);
        Assert.Contains("Max APK size", sourcePage);
        Assert.Contains("Job history", sourcePage);

        var filteredJobs = await client.GetStringAsync($"/admin/jobs?sourceId={sourceId}");
        Assert.Contains("Example upstream", filteredJobs);
        Assert.Contains("Succeeded with warnings", filteredJobs);
        Assert.Contains("over the 200 MB limit", filteredJobs);

        var importedAppPage = await client.GetStringAsync($"/admin/apps/{importedAppId}");
        Assert.Contains("Mirror provenance", importedAppPage);
        var importedAppSources = await client.GetStringAsync($"/admin/sources?appId={importedAppId}");
        Assert.Contains("Mirror provenance", importedAppSources);
        Assert.Contains("https://mirror.example", importedAppSources);

        var appToken = ExtractToken(appPage);
        var deleteVersion = await PostFormAsync(client, $"/admin/versions/{versionId}/delete", appToken);
        Assert.Equal(HttpStatusCode.Redirect, deleteVersion.StatusCode);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<NetfdsDbContext>();
            Assert.False(await db.AppVersions.AnyAsync(x => x.Id == versionId));
            Assert.False(await db.Apps.Where(x => x.Id == appId).Select(x => x.IsPublished).SingleAsync());
        }

        var sourcesPage = await client.GetStringAsync("/admin/sources");
        Assert.Contains("sourceId=", sourcesPage);
        var sourcesToken = ExtractToken(sourcesPage);

        var appsPage = await client.GetStringAsync("/admin/apps");
        var appsToken = ExtractToken(appsPage);
        Assert.Equal(HttpStatusCode.Redirect, (await PostFormAsync(client, $"/admin/apps/{appId}/delete", appsToken)).StatusCode);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<NetfdsDbContext>();
            Assert.False(await db.Apps.AnyAsync(x => x.Id == appId));
            Assert.False(await db.AppVersions.AnyAsync(x => x.AppId == appId));
            Assert.Null(await db.ImportSources.Where(x => x.Id == sourceId).Select(x => x.AppId).SingleAsync());
        }

        Assert.Equal(HttpStatusCode.Redirect, (await PostFormAsync(client, $"/admin/sources/{sourceId}/delete", sourcesToken)).StatusCode);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<NetfdsDbContext>();
            Assert.False(await db.ImportSources.AnyAsync(x => x.Id == sourceId));
        }

        var jobsPage = await client.GetStringAsync("/admin/jobs");
        var jobToken = ExtractToken(jobsPage);
        Assert.Equal(HttpStatusCode.Redirect, (await PostFormAsync(client, $"/admin/jobs/{jobId}/delete", jobToken)).StatusCode);
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<NetfdsDbContext>();
            Assert.False(await db.BackgroundJobs.AnyAsync(x => x.Id == jobId));
        }

        var logout = await PostFormAsync(client, "/admin/logout", ExtractToken(jobsPage));
        Assert.Equal(HttpStatusCode.Redirect, logout.StatusCode);
        Assert.Equal("/", logout.Headers.Location?.OriginalString);
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/admin")).StatusCode);
    }

    [Fact]
    public async Task GenerateSigningKeyRequiresBackupConfirmation()
    {
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        await SignInAsync(client);

        Guid repositoryId;
        string fingerprint;
        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<NetfdsDbContext>();
            var repository = await db.Repositories.SingleAsync(x => x.IsDefault);
            repositoryId = repository.Id;
            fingerprint = await db.SigningKeys
                .Where(x => x.RepositoryId == repositoryId && x.IsActive)
                .Select(x => x.CertificateSha256)
                .SingleAsync();
        }

        var signingPage = await client.GetStringAsync("/admin/signing");
        Assert.Contains("id=\"generateKeyDialog\"", signingPage);
        Assert.Contains("id=\"keyBackupForm\"", signingPage);
        Assert.Contains("name=\"confirmedFingerprint\"", signingPage);

        var token = ExtractToken(signingPage);
        var unconfirmed = await PostFormAsync(client, $"/admin/signing/generate?id={repositoryId}", token);
        Assert.Equal(HttpStatusCode.Redirect, unconfirmed.StatusCode);
        Assert.Equal("/admin/signing", unconfirmed.Headers.Location?.OriginalString);

        var warningPage = await client.GetStringAsync("/admin/signing");
        Assert.Contains("Download a backup of the current signing key", warningPage);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<NetfdsDbContext>();
            Assert.Equal(fingerprint, await db.SigningKeys
                .Where(x => x.RepositoryId == repositoryId && x.IsActive)
                .Select(x => x.CertificateSha256)
                .SingleAsync());
        }

        var confirmed = await PostFormAsync(client, $"/admin/signing/generate?id={repositoryId}", token, new Dictionary<string, string>
        {
            ["confirmedFingerprint"] = fingerprint,
        });
        Assert.Equal(HttpStatusCode.Redirect, confirmed.StatusCode);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<NetfdsDbContext>();
            var replacement = await db.SigningKeys
                .Where(x => x.RepositoryId == repositoryId && x.IsActive)
                .Select(x => x.CertificateSha256)
                .SingleAsync();
            Assert.NotEqual(fingerprint, replacement);
        }
    }

    private static async Task SignInAsync(HttpClient client)
    {
        var loginPage = await client.GetStringAsync("/admin/login");
        var token = ExtractToken(loginPage);
        var response = await PostFormAsync(client, "/admin/login", token, new Dictionary<string, string>
        {
            ["Username"] = "admin",
            ["Password"] = "test-password",
        });
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
    }

    private static async Task<HttpResponseMessage> PostFormAsync(
        HttpClient client,
        string path,
        string token,
        Dictionary<string, string>? fields = null)
    {
        var values = fields is null ? new Dictionary<string, string>() : new Dictionary<string, string>(fields);
        values["__RequestVerificationToken"] = token;
        return await client.PostAsync(path, new FormUrlEncodedContent(values));
    }

    private static string ExtractToken(string html)
    {
        var match = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"");
        Assert.True(match.Success, "Antiforgery token not found in page.");
        return match.Groups[1].Value;
    }
}
