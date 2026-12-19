using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Netfds.Core.Abstractions;
using Netfds.Core.Configuration;
using Netfds.Core.Domain;
using Netfds.Core.Models;
using Netfds.Infrastructure.Data;

namespace netfds.Core.Tests;

public sealed class DatabaseInitializerTests
{
    [Fact]
    public Task RenamesLegacyLowercaseBetaChannel() => AssertSingleCanonicalChannelAsync("beta");

    [Fact]
    public Task RenamesUppercaseBetaVariant() => AssertSingleCanonicalChannelAsync("BETA");

    [Fact]
    public Task MergesCaseVariantChannels() => AssertSingleCanonicalChannelAsync("beta", "Beta");

    private static async Task AssertSingleCanonicalChannelAsync(params string[] channelKeys)
    {
        var root = Path.Combine(Path.GetTempPath(), $"netfds-init-{Guid.CreateVersion7():N}");
        Directory.CreateDirectory(root);
        var dbOptions = new DbContextOptionsBuilder<NetfdsDbContext>()
            .UseSqlite($"Data Source={Path.Combine(root, "test.db")}")
            .Options;
        var db = new NetfdsDbContext(dbOptions);
        try
        {
            await db.Database.MigrateAsync();

            var repository = new Repository
            {
                Slug = "main",
                SlugNormalized = "main",
                DefaultName = "Test repo",
                NameJson = LocalizedText.ToJson("en-US", "Test repo"),
                DescriptionJson = LocalizedText.ToJson("en-US", "Description"),
                IsDefault = true,
            };
            foreach (var channelKey in channelKeys)
            {
                repository.ReleaseChannels.Add(new RepositoryReleaseChannel
                {
                    RepositoryId = repository.Id,
                    Key = channelKey,
                    NameJson = LocalizedText.ToJson("en-US", "Beta"),
                    DescriptionJson = LocalizedText.ToJson("en-US", "Pre-release versions."),
                });
            }

            db.Repositories.Add(repository);
            await db.SaveChangesAsync();

            var initializer = new DatabaseInitializer(
                db,
                new StubSigningKeys(),
                new StubPublisher(),
                Options.Create(new NetfdsOptions
                {
                    DataDirectory = root,
                    DefaultLocale = "en-US",
                    PublicBaseUrl = "https://example.org",
                }),
                NullLogger<DatabaseInitializer>.Instance);

            await initializer.InitializeAsync();

            db.ChangeTracker.Clear();
            var channels = await db.RepositoryReleaseChannels
                .AsNoTracking()
                .Where(x => x.RepositoryId == repository.Id)
                .ToListAsync();
            Assert.Single(channels);
            Assert.Equal(ReleaseChannelKeys.Beta, channels[0].Key);
        }
        finally
        {
            await db.DisposeAsync();
            try
            {
                Directory.Delete(root, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }

    private sealed class StubSigningKeys : ISigningKeyService
    {
        public Task<SigningKey> GenerateAsync(
            Guid repositoryId,
            string subject,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(new SigningKey { RepositoryId = repositoryId, Subject = subject });

        public Task<SigningKey> ImportPkcs12Async(
            Guid repositoryId,
            Stream pfx,
            string password,
            string alias,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<SigningMaterial> GetMaterialAsync(
            SigningKey key,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<System.Security.Cryptography.X509Certificates.X509Certificate2> GetCertificateAsync(
            SigningKey key,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();

        public Task<byte[]> ExportPfxAsync(
            SigningKey key,
            string password,
            CancellationToken cancellationToken = default) => throw new NotSupportedException();
    }

    private sealed class StubPublisher : IRepositoryPublisher
    {
        public Task PublishAsync(Guid repositoryId, string trigger, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        public string GetRepositoryRoot(Guid repositoryId) => string.Empty;

        public string? GetCurrentVersionDirectory(Guid repositoryId) => "current";
    }
}
