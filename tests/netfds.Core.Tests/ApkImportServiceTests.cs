using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Netfds.Core.Abstractions;
using Netfds.Core.Configuration;
using Netfds.Core.Domain;
using Netfds.Core.Models;
using Netfds.Infrastructure.Data;
using Netfds.Infrastructure.Import;

namespace netfds.Core.Tests;

public sealed class ApkImportServiceTests
{
    [Fact]
    public async Task PersistsReleaseChannelsOnNewVersions()
    {
        await using var fixture = await Fixture.CreateAsync();

        await fixture.Service.ImportAsync(
            fixture.RepositoryId,
            new MemoryStream([1, 2, 3]),
            "app.apk",
            releaseChannels: [ReleaseChannelKeys.Beta]);

        fixture.Db.ChangeTracker.Clear();
        var version = await fixture.Db.AppVersions.SingleAsync();
        Assert.Equal(new[] { ReleaseChannelKeys.Beta }, JsonValue.DeserializeList(version.ReleaseChannelsJson));
    }

    [Fact]
    public async Task LeavesReleaseChannelsEmptyWhenNotSpecified()
    {
        await using var fixture = await Fixture.CreateAsync();

        await fixture.Service.ImportAsync(
            fixture.RepositoryId,
            new MemoryStream([1, 2, 3]),
            "app.apk");

        fixture.Db.ChangeTracker.Clear();
        var version = await fixture.Db.AppVersions.SingleAsync();
        Assert.Empty(JsonValue.DeserializeList(version.ReleaseChannelsJson));
    }

    private sealed class Fixture : IAsyncDisposable
    {
        private readonly string _root;

        private Fixture(string root, NetfdsDbContext db, ApkImportService service, Guid repositoryId)
        {
            _root = root;
            Db = db;
            Service = service;
            RepositoryId = repositoryId;
        }

        public NetfdsDbContext Db { get; }
        public ApkImportService Service { get; }
        public Guid RepositoryId { get; }

        public static async Task<Fixture> CreateAsync()
        {
            var root = Path.Combine(Path.GetTempPath(), $"netfds-import-{Guid.CreateVersion7():N}");
            Directory.CreateDirectory(root);
            var dbOptions = new DbContextOptionsBuilder<NetfdsDbContext>()
                .UseSqlite($"Data Source={Path.Combine(root, "test.db")}")
                .Options;
            var db = new NetfdsDbContext(dbOptions);
            await db.Database.EnsureCreatedAsync();

            var repository = new Repository
            {
                Slug = "main",
                SlugNormalized = "main",
                DefaultName = "Test repo",
                NameJson = LocalizedText.ToJson("en-US", "Test repo"),
                DescriptionJson = LocalizedText.ToJson("en-US", "Description"),
                IsDefault = true,
            };
            db.Repositories.Add(repository);

            var blob = new Blob
            {
                Sha256 = new string('a', 64),
                Size = 3,
                RelativePath = "aa/" + new string('a', 64),
                ContentType = "application/vnd.android.package-archive",
                OriginalFileName = "app.apk",
            };
            db.Blobs.Add(blob);
            await db.SaveChangesAsync();

            var service = new ApkImportService(
                db,
                new StubBlobService(blob),
                new StubInspector(),
                new StubPublisher(),
                Options.Create(new NetfdsOptions { DefaultLocale = "en-US" }));

            return new Fixture(root, db, service, repository.Id);
        }

        public async ValueTask DisposeAsync()
        {
            await Db.DisposeAsync();
            try
            {
                Directory.Delete(_root, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }

    private sealed class StubBlobService(Blob blob) : IBlobService
    {
        public Task<Blob> SaveAsync(
            Stream source,
            string? originalFileName,
            string contentType,
            CancellationToken cancellationToken = default) => Task.FromResult(blob);

        public Task<Blob> SaveBytesAsync(
            byte[] bytes,
            string? originalFileName,
            string contentType,
            CancellationToken cancellationToken = default) => Task.FromResult(blob);

        public Task<Stream?> OpenReadAsync(string sha256, CancellationToken cancellationToken = default) =>
            Task.FromResult<Stream?>(new MemoryStream([1, 2, 3]));
    }

    private sealed class StubInspector : IApkInspector
    {
        public Task<ApkInspectionResult> InspectAsync(Stream apk, CancellationToken cancellationToken = default) =>
            Task.FromResult(new ApkInspectionResult
            {
                PackageName = "org.example.app",
                VersionCode = 42,
                VersionName = "1.2.3",
            });
    }

    private sealed class StubPublisher : IRepositoryPublisher
    {
        public Task PublishAsync(Guid repositoryId, string trigger, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public string GetRepositoryRoot(Guid repositoryId) => string.Empty;

        public string? GetCurrentVersionDirectory(Guid repositoryId) => null;
    }
}
