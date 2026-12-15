using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Netfds.Core.Abstractions;
using Netfds.Core.Configuration;
using Netfds.Core.Domain;

namespace Netfds.Infrastructure.Data;

public sealed class DatabaseInitializer(
    NetfdsDbContext db,
    ISigningKeyService signingKeys,
    IRepositoryPublisher publisher,
    IOptions<NetfdsOptions> netfdsOptions,
    ILogger<DatabaseInitializer> logger)
{
    private static readonly string[] DefaultCategories =
    [
        "Connectivity", "Development", "Games", "Graphics", "Internet", "Money", "Multimedia",
        "Navigation", "Phone & SMS", "Reading", "Science & Education", "Security",
        "Sports & Health", "System", "Theming", "Time", "Writing",
    ];

    private static readonly string[] DefaultAntiFeatures =
    [
        "Ads", "Tracking", "NonFreeNet", "NonFreeAdd", "NonFreeDep", "NonFreeAssets",
        "KnownVuln", "DisabledAlgorithm", "NSFW", "UpstreamNonFree", "NoSourceSince",
    ];

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        var options = netfdsOptions.Value;
        Directory.CreateDirectory(options.DataDirectory);
        if (db.Database.IsNpgsql())
        {
            // The optional PostgreSQL deployment uses the current model directly.
            // SQLite, the default, evolves through checked-in migrations.
            await db.Database.EnsureCreatedAsync(cancellationToken);
        }
        else
        {
            await db.Database.MigrateAsync(cancellationToken);
        }

        var repository = await db.Repositories
            .Include(x => x.Categories)
            .Include(x => x.AntiFeatures)
            .Include(x => x.ReleaseChannels)
            .FirstOrDefaultAsync(x => x.IsDefault, cancellationToken);

        if (repository is null)
        {
            repository = new Repository
            {
                Slug = options.DefaultRepoSlug,
                SlugNormalized = options.DefaultRepoSlug.ToLowerInvariant(),
                DefaultName = "netfds repository",
                NameJson = LocalizedText.ToJson(options.DefaultLocale, "netfds repository"),
                DescriptionJson = LocalizedText.ToJson(options.DefaultLocale, "A repository served by netfds."),
                Address = $"{options.PublicBaseUrl.TrimEnd('/')}{options.RepoPathPrefix.TrimEnd('/')}/repo",
                WebBaseUrl = options.PublicBaseUrl.TrimEnd('/'),
                IsDefault = true,
                IsEnabled = true,
                CreatedAt = DateTimeOffset.UtcNow,
                UpdatedAt = DateTimeOffset.UtcNow,
            };
            db.Repositories.Add(repository);
            await db.SaveChangesAsync(cancellationToken);
            logger.LogInformation("Created default repository {Slug}", repository.Slug);
        }

        if (repository.Categories.Count == 0)
        {
            db.RepositoryCategories.AddRange(DefaultCategories.Select(category => new RepositoryCategory
            {
                RepositoryId = repository.Id,
                Key = category,
                NameJson = LocalizedText.ToJson(options.DefaultLocale, category),
            }));
        }

        if (repository.AntiFeatures.Count == 0)
        {
            db.RepositoryAntiFeatures.AddRange(DefaultAntiFeatures.Select(antiFeature => new RepositoryAntiFeature
            {
                RepositoryId = repository.Id,
                Key = antiFeature,
                NameJson = LocalizedText.ToJson(options.DefaultLocale, antiFeature),
            }));
        }

        if (repository.ReleaseChannels.Count == 0)
        {
            db.RepositoryReleaseChannels.Add(new RepositoryReleaseChannel
            {
                RepositoryId = repository.Id,
                Key = "beta",
                NameJson = LocalizedText.ToJson(options.DefaultLocale, "Beta"),
                DescriptionJson = LocalizedText.ToJson(options.DefaultLocale, "Pre-release versions."),
            });
        }

        await db.SaveChangesAsync(cancellationToken);

        if (!await db.SigningKeys.AnyAsync(x => x.RepositoryId == repository.Id, cancellationToken))
        {
            await signingKeys.GenerateAsync(
                repository.Id,
                $"CN={repository.DefaultName.Replace(",", " ")}, O=netfds",
                cancellationToken);
            logger.LogInformation("Generated signing key for repository {Slug}", repository.Slug);
        }

        if (publisher.GetCurrentVersionDirectory(repository.Id) is null)
        {
            try
            {
                await publisher.PublishAsync(repository.Id, "startup", cancellationToken);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Initial repository publish failed.");
            }
        }
    }
}
