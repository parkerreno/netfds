using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Netfds.Core.Abstractions;
using Netfds.Core.Domain;
using Netfds.Infrastructure.Data;

namespace Netfds.Infrastructure.Jobs;

public interface IJobHandler
{
    string Type { get; }
    Task HandleAsync(BackgroundJob job, CancellationToken cancellationToken);
}

public sealed class JobWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<JobWorker> logger) : BackgroundService
{
    private readonly string _workerId = $"{Environment.MachineName}-{Guid.CreateVersion7():N}";

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await RecoverStaleJobsAsync(stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                BackgroundJob? job;
                await using (var scope = scopeFactory.CreateAsyncScope())
                {
                    var queue = scope.ServiceProvider.GetRequiredService<IJobQueue>();
                    job = await queue.ClaimNextAsync(_workerId, TimeSpan.FromMinutes(10), stoppingToken);
                }

                if (job is null)
                {
                    await Task.Delay(TimeSpan.FromSeconds(3), stoppingToken);
                    continue;
                }

                await using var jobScope = scopeFactory.CreateAsyncScope();
                var handlers = jobScope.ServiceProvider.GetServices<IJobHandler>();
                var handler = handlers.FirstOrDefault(x => x.Type.Equals(job.Type, StringComparison.Ordinal));
                if (handler is null)
                {
                    await jobScope.ServiceProvider.GetRequiredService<IJobQueue>()
                        .FailAsync(job.Id, $"No job handler registered for '{job.Type}'.", cancellationToken: stoppingToken);
                    continue;
                }

                try
                {
                    await handler.HandleAsync(job, stoppingToken);
                    await jobScope.ServiceProvider.GetRequiredService<IJobQueue>()
                        .CompleteAsync(job.Id, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Background job {JobId} ({JobType}) failed", job.Id, job.Type);
                    await jobScope.ServiceProvider.GetRequiredService<IJobQueue>()
                        .FailAsync(job.Id, ex.ToString(), cancellationToken: stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Background job worker loop failed");
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }

    private async Task RecoverStaleJobsAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<NetfdsDbContext>();
            var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            await db.BackgroundJobs
                .Where(x => x.Status == JobStatus.Running && (x.LeaseUntilMs == null || x.LeaseUntilMs < now))
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(x => x.Status, JobStatus.Pending)
                    .SetProperty(x => x.LeaseOwner, (string?)null)
                    .SetProperty(x => x.LeaseUntilMs, (long?)null)
                    .SetProperty(x => x.UpdatedAtMs, now), cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not recover stale background jobs.");
        }
    }
}
