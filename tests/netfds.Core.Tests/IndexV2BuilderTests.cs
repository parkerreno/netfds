using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Netfds.Core.Configuration;
using Netfds.Core.Domain;
using Netfds.Core.Fdroid;
using Netfds.Core.Models;
using Netfds.Infrastructure.Data;
using Netfds.Infrastructure.Publishing;

namespace netfds.Core.Tests;

public sealed class IndexV2BuilderTests
{
    [Fact]
    public async Task BuildsClientCompatibleIndex()
    {
        var root = Path.Combine(Path.GetTempPath(), $"netfds-index-{Guid.CreateVersion7():N}");
        Directory.CreateDirectory(root);
        var dbPath = Path.Combine(root, "test.db");
        try
        {
            var options = new DbContextOptionsBuilder<NetfdsDbContext>()
                .UseSqlite($"Data Source={dbPath}")
                .Options;
            await using var db = new NetfdsDbContext(options);
            await db.Database.EnsureCreatedAsync();

            var repository = new Repository
            {
                Slug = "main",
                SlugNormalized = "main",
                DefaultName = "Test repo",
                NameJson = LocalizedText.ToJson("en-US", "Test repo"),
                DescriptionJson = LocalizedText.ToJson("en-US", "Description"),
                IsDefault = true,
                Timestamp = 1,
            };
            var apk = new Blob
            {
                Sha256 = new string('a', 64),
                Size = 1234,
                RelativePath = "aa/" + new string('a', 64),
                ContentType = "application/vnd.android.package-archive",
                OriginalFileName = "test.apk",
            };
            var icon = new Blob
            {
                Sha256 = new string('b', 64),
                Size = 10,
                RelativePath = "bb/" + new string('b', 64),
                ContentType = "image/png",
                OriginalFileName = "icon.png",
            };
            db.Blobs.AddRange(apk, icon);
            db.Repositories.Add(repository);

            var app = new App
            {
                RepositoryId = repository.Id,
                PackageName = "org.example.app",
                PackageNameNormalized = "org.example.app",
                DefaultName = "Example",
                NameJson = LocalizedText.ToJson("en-US", "Example"),
                SummaryJson = LocalizedText.ToJson("en-US", "Summary"),
                Added = 1000,
                LastUpdated = 2000,
                IsPublished = true,
                PreferredSigner = new string('c', 64),
                IconBlobId = icon.Sha256,
            };
            app.Versions.Add(new AppVersion
            {
                VersionCode = 42,
                VersionName = "1.2.3",
                ApkBlobId = apk.Sha256,
                FileName = "org.example.app-42.apk",
                Sha256 = apk.Sha256,
                Size = apk.Size,
                Added = 1500,
                MinSdk = 23,
                TargetSdk = 34,
                SignerSha256Json = JsonValue.SerializeList([new string('c', 64)]),
                PermissionsJson = """[{"name":"android.permission.INTERNET"}]""",
                ReleaseChannelsJson = JsonValue.SerializeList(["beta"]),
                IsPublished = true,
            });
            db.Apps.Add(app);
            await db.SaveChangesAsync();

            var builder = new IndexV2Builder(
                db,
                Options.Create(new NetfdsOptions
                {
                    DefaultLocale = "en-US",
                    PublicBaseUrl = "https://example.org",
                    RepoPathPrefix = "/fdroid",
                    DefaultRepoSlug = "main",
                }));
            var output = Path.Combine(root, "output");
            var result = await builder.BuildAsync(repository.Id, output, 42_000, CancellationToken.None);

            Assert.Equal(1, result.NumPackages);
            Assert.Equal(42_000, result.Timestamp);
            Assert.Contains(result.Files, x => x.RelativePath == "org.example.app-42.apk");
            Assert.Contains(result.Files, x => x.RelativePath.StartsWith("org.example.app/en-US/icon_", StringComparison.Ordinal));

            var json = await File.ReadAllTextAsync(result.IndexPath);
            var index = JsonSerializer.Deserialize<IndexV2>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web));
            Assert.NotNull(index);
            Assert.Equal("https://example.org/fdroid/repo", index.Repo.Address);
            var package = index.Packages["org.example.app"];
            Assert.Equal("Example", package.Metadata.Name!["en-US"]);
            var version = package.Versions[new string('a', 64)];
            Assert.Equal("/org.example.app-42.apk", version.File.Name);
            Assert.StartsWith("/", package.Metadata.Icon!["en-US"].Name);
            Assert.Equal(42, version.Manifest.VersionCode);
            Assert.Equal(23, version.Manifest.UsesSdk!.MinSdkVersion);
            Assert.Equal(34, version.Manifest.UsesSdk.TargetSdkVersion);
            Assert.Equal(64, version.File.Sha256.Length);
            Assert.NotNull(version.ReleaseChannels);
            Assert.Equal(new[] { ReleaseChannelKeys.Beta }, version.ReleaseChannels);
            Assert.NotNull(index.Repo.ReleaseChannels);
            Assert.Contains(ReleaseChannelKeys.Beta, index.Repo.ReleaseChannels.Keys);
            Assert.DoesNotContain("beta", index.Repo.ReleaseChannels.Keys);
        }
        finally
        {
            try
            {
                Directory.Delete(root, recursive: true);
            }
            catch
            {
                // Test cleanup is best-effort.
            }
        }
    }
}
