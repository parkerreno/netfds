using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Netfds.Core.Abstractions;
using Netfds.Core.Domain;
using Netfds.Infrastructure.Data;

namespace Netfds.Infrastructure.Import;

public sealed class SourceScheduler(
    IServiceScopeFactory scopeFactory,
    ILogger<SourceScheduler> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await TickAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Import source scheduler failed");
            }

            await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
        }
    }

    private async Task TickAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<NetfdsDbContext>();
        var queue = scope.ServiceProvider.GetRequiredService<IJobQueue>();
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        var due = await db.ImportSources
            .Where(x => x.IsEnabled && (x.NextRunAtMs == null || x.NextRunAtMs <= now))
            .OrderBy(x => x.NextRunAtMs)
            .Take(20)
            .ToListAsync(cancellationToken);

        foreach (var source in due)
        {
            source.NextRunAtMs = now + (Math.Max(1, source.IntervalMinutes) * 60_000L);
            await db.SaveChangesAsync(cancellationToken);

            if (source.Type == ImportSourceType.GitHubRelease)
            {
                await queue.EnqueueAsync(
                    GitHubSourceJobHandler.JobType,
                    new GitHubSourcePayload(source.Id),
                    coalescingKey: $"github:{source.Id}",
                    cancellationToken: cancellationToken);
            }
            else if (source.Type == ImportSourceType.MirrorRepo)
            {
                await queue.EnqueueAsync(
                    MirrorSourceJobHandler.JobType,
                    new MirrorSourcePayload(source.Id),
                    coalescingKey: $"mirror:{source.Id}",
                    cancellationToken: cancellationToken);
            }
        }
    }
}
