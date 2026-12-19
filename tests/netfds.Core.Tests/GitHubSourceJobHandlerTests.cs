using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Netfds.Core.Abstractions;
using Netfds.Core.Configuration;
using Netfds.Core.Domain;
using Netfds.Core.Models;
using Netfds.Infrastructure.Data;
using Netfds.Infrastructure.Import;
using Netfds.Infrastructure.Jobs;

namespace netfds.Core.Tests;

public sealed class GitHubSourceJobHandlerTests
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task TreatPrereleaseAsBetaTagsIncludedPrereleases()
    {
        await using var fixture = await Fixture.CreateAsync(treatPrereleaseAsBeta: true);

        await fixture.Handler.HandleAsync(fixture.Job, CancellationToken.None);

        Assert.Equal(2, fixture.Importer.Calls.Count);
        var beta = Assert.Single(fixture.Importer.Calls, x => x.SourceUrl!.EndsWith("/beta.apk", StringComparison.Ordinal));
        Assert.Equal(new[] { ReleaseChannelKeys.Beta }, beta.ReleaseChannels);
        var stable = Assert.Single(fixture.Importer.Calls, x => x.SourceUrl!.EndsWith("/stable.apk", StringComparison.Ordinal));
        Assert.Null(stable.ReleaseChannels);
        Assert.Empty(fixture.JobQueue.Warnings);
    }

    [Fact]
    public async Task PrereleasesStayStableWhenTreatAsBetaDisabled()
    {
        await using var fixture = await Fixture.CreateAsync(treatPrereleaseAsBeta: false);

        await fixture.Handler.HandleAsync(fixture.Job, CancellationToken.None);

        var beta = Assert.Single(fixture.Importer.Calls, x => x.SourceUrl!.EndsWith("/beta.apk", StringComparison.Ordinal));
        Assert.Null(beta.ReleaseChannels);
    }

    [Fact]
    public async Task TreatPrereleaseAsBetaRetagsExistingPublishedVersion()
    {
        await using var fixture = await Fixture.CreateAsync(treatPrereleaseAsBeta: true, seedExistingPrerelease: true);

        await fixture.Handler.HandleAsync(fixture.Job, CancellationToken.None);

        var existing = await fixture.Db.AppVersions.SingleAsync(x => x.SourceUrl!.EndsWith("/beta.apk"));
        Assert.Equal(new[] { ReleaseChannelKeys.Beta }, JsonValue.DeserializeList(existing.ReleaseChannelsJson));
        Assert.Contains(fixture.RepositoryId, fixture.Publisher.Published);
        Assert.Single(fixture.Importer.Calls);
    }

    [Theory]
    [InlineData("beta")]
    [InlineData("BETA")]
    public async Task TreatPrereleaseAsBetaUpgradesCaseVariantTag(string existingChannel)
    {
        await using var fixture = await Fixture.CreateAsync(
            treatPrereleaseAsBeta: true,
            seedExistingPrerelease: true,
            existingChannels: [existingChannel]);

        await fixture.Handler.HandleAsync(fixture.Job, CancellationToken.None);

        var existing = await fixture.Db.AppVersions.SingleAsync(x => x.SourceUrl!.EndsWith("/beta.apk"));
        Assert.Equal(new[] { ReleaseChannelKeys.Beta }, JsonValue.DeserializeList(existing.ReleaseChannelsJson));
        Assert.Contains(fixture.RepositoryId, fixture.Publisher.Published);
    }

    [Fact]
    public async Task OversizedAssetCompletesJobWithWarning()
    {
        await using var fixture = await Fixture.CreateAsync(
            treatPrereleaseAsBeta: false,
            maxAssetBytes: 2,
            assetSize: 3);

        await fixture.Handler.HandleAsync(fixture.Job, CancellationToken.None);

        Assert.Empty(fixture.Importer.Calls);
        var warning = Assert.Single(fixture.JobQueue.Warnings);
        Assert.Contains("over the", warning);
        Assert.Contains("beta.apk", warning);

        var run = await fixture.Db.ImportSourceRuns.SingleAsync();
        Assert.Equal(JobStatus.CompletedWithWarnings, run.Status);
        Assert.Contains("over the", run.Message);
    }

    private sealed class Fixture : IAsyncDisposable
    {
        private readonly string _root;

        private Fixture(
            string root,
            NetfdsDbContext db,
            GitHubSourceJobHandler handler,
            RecordingImporter importer,
            RecordingPublisher publisher,
            RecordingJobQueue jobQueue,
            BackgroundJob job,
            Guid repositoryId)
        {
            _root = root;
            Db = db;
            Handler = handler;
            Importer = importer;
            Publisher = publisher;
            JobQueue = jobQueue;
            Job = job;
            RepositoryId = repositoryId;
        }

        public NetfdsDbContext Db { get; }
        public GitHubSourceJobHandler Handler { get; }
        public RecordingImporter Importer { get; }
        public RecordingPublisher Publisher { get; }
        public RecordingJobQueue JobQueue { get; }
        public BackgroundJob Job { get; }
        public Guid RepositoryId { get; }

        public static async Task<Fixture> CreateAsync(
            bool treatPrereleaseAsBeta,
            bool seedExistingPrerelease = false,
            IReadOnlyList<string>? existingChannels = null,
            long maxAssetBytes = 209_715_200,
            long assetSize = 3)
        {
            var root = Path.Combine(Path.GetTempPath(), $"netfds-github-{Guid.CreateVersion7():N}");
            Directory.CreateDirectory(root);
            var dbPath = Path.Combine(root, "test.db");
            var dbOptions = new DbContextOptionsBuilder<NetfdsDbContext>()
                .UseSqlite($"Data Source={dbPath}")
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

            var config = new GitHubSourceConfig
            {
                Owner = "example",
                Repository = "app",
                IncludePrerelease = true,
                TreatPrereleaseAsBeta = treatPrereleaseAsBeta,
                MaxReleases = 2,
                MaxAssetsPerRun = 10,
                MaxAssetBytes = maxAssetBytes,
            };
            var source = new ImportSource
            {
                RepositoryId = repository.Id,
                Type = ImportSourceType.GitHubRelease,
                Name = "example/app",
                ConfigJson = JsonSerializer.Serialize(config, JsonOptions),
                IsEnabled = true,
                IntervalMinutes = 60,
            };
            db.ImportSources.Add(source);

            if (seedExistingPrerelease)
            {
                var apkBlob = new Blob
                {
                    Sha256 = new string('b', 64),
                    Size = 3,
                    RelativePath = "bb/" + new string('b', 64),
                    ContentType = "application/vnd.android.package-archive",
                    OriginalFileName = "beta.apk",
                };
                db.Blobs.Add(apkBlob);

                var app = new App
                {
                    RepositoryId = repository.Id,
                    PackageName = "org.example.app",
                    PackageNameNormalized = "org.example.app",
                    DefaultName = "Example",
                    NameJson = LocalizedText.ToJson("en-US", "Example"),
                    SummaryJson = "{}",
                    DescriptionJson = "{}",
                    Added = 1,
                    LastUpdated = 1,
                    IsPublished = true,
                };
                app.Versions.Add(new AppVersion
                {
                    VersionCode = 2,
                    VersionName = "2.0-beta",
                    ApkBlobId = apkBlob.Sha256,
                    FileName = "beta.apk",
                    Sha256 = apkBlob.Sha256,
                    Size = 3,
                    Added = 2,
                    SourceUrl = "https://example.org/downloads/beta.apk",
                    ReleaseChannelsJson = JsonValue.SerializeList(existingChannels ?? []),
                    IsPublished = true,
                    IsDraft = false,
                });
                db.Apps.Add(app);
            }

            await db.SaveChangesAsync();

            var http = new HttpClient(new StubHttpHandler(assetSize));
            var github = new GitHubReleaseClient(
                http,
                Options.Create(new GitHubOptions()),
                NullLogger<GitHubReleaseClient>.Instance);
            var importer = new RecordingImporter();
            var publisher = new RecordingPublisher();
            var jobQueue = new RecordingJobQueue();
            var handler = new GitHubSourceJobHandler(db, github, importer, publisher, jobQueue);
            var job = new BackgroundJob
            {
                Type = GitHubSourceJobHandler.JobType,
                PayloadJson = JsonSerializer.Serialize(new GitHubSourcePayload(source.Id), JsonOptions),
            };

            return new Fixture(root, db, handler, importer, publisher, jobQueue, job, repository.Id);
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

    private sealed class StubHttpHandler(long assetSize) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            var url = request.RequestUri!.ToString();
            if (url.Contains("/releases", StringComparison.Ordinal))
            {
                var releases = new object[]
                {
                    new
                    {
                        id = 2L,
                        tag_name = "v2.0-beta",
                        name = "v2.0-beta",
                        draft = false,
                        prerelease = true,
                        published_at = DateTimeOffset.UtcNow,
                        assets = new object[]
                        {
                            new
                            {
                                id = 22L,
                                name = "beta.apk",
                                browser_download_url = "https://example.org/downloads/beta.apk",
                                size = assetSize,
                                content_type = "application/vnd.android.package-archive",
                            },
                        },
                    },
                    new
                    {
                        id = 1L,
                        tag_name = "v1.0",
                        name = "v1.0",
                        draft = false,
                        prerelease = false,
                        published_at = DateTimeOffset.UtcNow,
                        assets = new object[]
                        {
                            new
                            {
                                id = 11L,
                                name = "stable.apk",
                                browser_download_url = "https://example.org/downloads/stable.apk",
                                size = assetSize,
                                content_type = "application/vnd.android.package-archive",
                            },
                        },
                    },
                };
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(
                        JsonSerializer.Serialize(releases, JsonOptions),
                        Encoding.UTF8,
                        "application/json"),
                });
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new ByteArrayContent([1, 2, 3]),
            });
        }
    }

    private sealed class RecordingImporter : IApkImportService
    {
        public List<ImportCall> Calls { get; } = [];

        public Task<ApkImportResult> ImportAsync(
            Guid repositoryId,
            Stream apk,
            string fileName,
            bool publishImmediately = false,
            string? sourceUrl = null,
            IReadOnlyList<string>? releaseChannels = null,
            CancellationToken cancellationToken = default)
        {
            Calls.Add(new ImportCall(fileName, sourceUrl, releaseChannels));
            return Task.FromResult(new ApkImportResult(
                Guid.NewGuid(),
                Guid.NewGuid(),
                "org.example.app",
                1,
                false,
                true,
                []));
        }
    }

    private sealed record ImportCall(string FileName, string? SourceUrl, IReadOnlyList<string>? ReleaseChannels);

    private sealed class RecordingPublisher : IRepositoryPublisher
    {
        public List<Guid> Published { get; } = [];

        public Task PublishAsync(Guid repositoryId, string trigger, CancellationToken cancellationToken = default)
        {
            Published.Add(repositoryId);
            return Task.CompletedTask;
        }

        public string GetRepositoryRoot(Guid repositoryId) => string.Empty;

        public string? GetCurrentVersionDirectory(Guid repositoryId) => null;
    }

    private sealed class RecordingJobQueue : IJobQueue
    {
        public List<string> Warnings { get; } = [];
        public Task<Guid> EnqueueAsync(
            string type,
            object payload,
            string? coalescingKey = null,
            int priority = 0,
            TimeSpan? delay = null,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<BackgroundJob?> ClaimNextAsync(
            string workerId,
            TimeSpan lease,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task CompleteAsync(Guid jobId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task CompleteWithWarningsAsync(Guid jobId, string summary, CancellationToken cancellationToken = default)
        {
            Warnings.Add(summary);
            return Task.CompletedTask;
        }

        public Task FailAsync(
            Guid jobId,
            string error,
            TimeSpan? retryDelay = null,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task UpdateProgressAsync(
            Guid jobId,
            string progress,
            CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
