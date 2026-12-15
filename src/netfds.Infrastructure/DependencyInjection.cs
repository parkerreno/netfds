using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Netfds.Core.Abstractions;
using Netfds.Core.Configuration;
using Netfds.Infrastructure.Apk;
using Netfds.Infrastructure.Data;
using Netfds.Infrastructure.Publishing;
using Netfds.Infrastructure.Signing;
using Netfds.Infrastructure.Storage;

namespace Netfds.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddNetfdsInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration,
        string contentRootPath)
    {
        services.Configure<NetfdsOptions>(configuration.GetSection("Netfds"));
        services.PostConfigure<NetfdsOptions>(options =>
        {
            if (!Path.IsPathRooted(options.DataDirectory))
            {
                options.DataDirectory = Path.Combine(contentRootPath, options.DataDirectory);
            }

            options.DataDirectory = Path.GetFullPath(options.DataDirectory);
        });
        services.AddOptions<StorageOptions>()
            .Configure<Microsoft.Extensions.Options.IOptions<NetfdsOptions>, IConfiguration>((options, netfds, config) =>
            {
                var dataDirectory = netfds.Value.DataDirectory;
                options.BlobDirectory = Path.GetFullPath(
                    config["Storage:BlobDirectory"] ?? Path.Combine(dataDirectory, "blobs"));
                options.RepoDirectory = Path.GetFullPath(
                    config["Storage:RepoDirectory"] ?? Path.Combine(dataDirectory, "repo"));
            });
        services.Configure<DatabaseOptions>(configuration.GetSection("Database"));
        services.Configure<AuthOptions>(configuration.GetSection("Auth"));
        services.Configure<GitHubOptions>(configuration.GetSection("GitHub"));

        services.AddDbContext<NetfdsDbContext>((provider, options) =>
        {
            var settings = provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<DatabaseOptions>>().Value;
            var netfds = provider.GetRequiredService<Microsoft.Extensions.Options.IOptions<NetfdsOptions>>().Value;
            var configuration = provider.GetRequiredService<IConfiguration>();
            var connectionString = configuration.GetConnectionString("netfds");
            var providerName = settings.Provider.Trim();

            if (providerName.Equals("Postgres", StringComparison.OrdinalIgnoreCase) ||
                providerName.Equals("PostgreSQL", StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrWhiteSpace(connectionString))
                {
                    throw new InvalidOperationException("ConnectionStrings:netfds is required for PostgreSQL.");
                }

                options.UseNpgsql(connectionString);
            }
            else
            {
                connectionString ??= Path.Combine(netfds.DataDirectory, "netfds.db");
                if (!connectionString.Contains("Data Source=", StringComparison.OrdinalIgnoreCase))
                {
                    connectionString = $"Data Source={connectionString}";
                }

                options.UseSqlite(connectionString);
            }
        });

        services.AddHttpContextAccessor();
        services.AddSingleton<IBlobStore, FileSystemBlobStore>();
        services.AddScoped<IAdminAudit, AdminAudit>();
        services.AddScoped<IBlobService, BlobService>();
        services.AddSingleton<IApkInspector, AlphaOmegaApkInspector>();
        services.AddSingleton<IJarSigner, JarSigner>();
        services.AddScoped<ISigningKeyService, SigningKeyService>();
        services.AddScoped<IIndexV2Builder, IndexV2Builder>();
        services.AddScoped<IRepositoryPublisher, RepositoryPublisher>();
        services.AddScoped<IApkImportService, Import.ApkImportService>();
        services.AddScoped<IJobQueue, Jobs.JobQueue>();
        services.AddScoped<Jobs.IJobHandler, PublishRepositoryJobHandler>();
        services.AddScoped<Jobs.IJobHandler, Import.GitHubSourceJobHandler>();
        services.AddScoped<Jobs.IJobHandler, Import.MirrorSourceJobHandler>();
        services.AddHttpClient<Import.GitHubReleaseClient>(client => client.Timeout = TimeSpan.FromMinutes(5));
        services.AddHttpClient<Import.RemoteRepoClient>(client =>
        {
            client.Timeout = TimeSpan.FromMinutes(10);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("netfds/1.0");
        });
        services.AddHostedService<Jobs.JobWorker>();
        services.AddHostedService<Import.SourceScheduler>();
        services.AddScoped<DatabaseInitializer>();

        return services;
    }
}
