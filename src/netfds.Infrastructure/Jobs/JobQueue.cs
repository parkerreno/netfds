using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Netfds.Core.Abstractions;
using Netfds.Core.Domain;
using Netfds.Infrastructure.Data;

namespace Netfds.Infrastructure.Jobs;

public sealed class JobQueue(NetfdsDbContext db) : IJobQueue
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<Guid> EnqueueAsync(
        string type,
        object payload,
        string? coalescingKey = null,
        int priority = 0,
        TimeSpan? delay = null,
        CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var payloadJson = JsonSerializer.Serialize(payload, JsonOptions);

        if (!string.IsNullOrWhiteSpace(coalescingKey))
        {
            var existing = await db.BackgroundJobs
                .Where(x => x.CoalescingKey == coalescingKey &&
                            (x.Status == JobStatus.Pending || x.Status == JobStatus.Running))
                .OrderByDescending(x => x.Priority)
                .FirstOrDefaultAsync(cancellationToken);
            if (existing is not null)
            {
                existing.PayloadJson = payloadJson;
                existing.RunAtMs = now + (long)(delay?.TotalMilliseconds ?? 0);
                existing.Priority = priority;
                existing.UpdatedAtMs = now;
                await db.SaveChangesAsync(cancellationToken);
                return existing.Id;
            }
        }

        var job = new BackgroundJob
        {
            Type = type,
            PayloadJson = payloadJson,
            CoalescingKey = coalescingKey,
            Priority = priority,
            RunAtMs = now + (long)(delay?.TotalMilliseconds ?? 0),
            CreatedAtMs = now,
            UpdatedAtMs = now,
        };
        db.BackgroundJobs.Add(job);
        await db.SaveChangesAsync(cancellationToken);
        return job.Id;
    }

    public async Task<BackgroundJob?> ClaimNextAsync(string workerId, TimeSpan lease, CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var candidate = await db.BackgroundJobs
            .AsNoTracking()
            .Where(x => (x.Status == JobStatus.Pending || (x.Status == JobStatus.Running && x.LeaseUntilMs < now)) &&
                        x.RunAtMs <= now)
            .OrderByDescending(x => x.Priority)
            .ThenBy(x => x.RunAtMs)
            .FirstOrDefaultAsync(cancellationToken);

        if (candidate is null)
        {
            return null;
        }

        var affected = await db.BackgroundJobs
            .Where(x => x.Id == candidate.Id &&
                        (x.Status == JobStatus.Pending || (x.Status == JobStatus.Running && x.LeaseUntilMs < now)))
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(x => x.Status, JobStatus.Running)
                .SetProperty(x => x.LeaseOwner, workerId)
                .SetProperty(x => x.LeaseUntilMs, now + (long)lease.TotalMilliseconds)
                .SetProperty(x => x.UpdatedAtMs, now), cancellationToken);

        if (affected == 0)
        {
            return null;
        }

        candidate.Status = JobStatus.Running;
        candidate.LeaseOwner = workerId;
        candidate.LeaseUntilMs = now + (long)lease.TotalMilliseconds;
        candidate.UpdatedAtMs = now;
        return candidate;
    }

    public async Task CompleteAsync(Guid jobId, CancellationToken cancellationToken = default)
    {
        var job = await db.BackgroundJobs.SingleOrDefaultAsync(x => x.Id == jobId, cancellationToken);
        if (job is null)
        {
            return;
        }

        if (job.Status == JobStatus.Running)
        {
            job.Status = JobStatus.Succeeded;
        }

        job.LeaseUntilMs = null;
        job.LeaseOwner = null;
        job.LastError = null;
        job.UpdatedAtMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task CompleteWithWarningsAsync(Guid jobId, string summary, CancellationToken cancellationToken = default)
    {
        var job = await db.BackgroundJobs.SingleOrDefaultAsync(x => x.Id == jobId, cancellationToken);
        if (job is null)
        {
            return;
        }

        job.Status = JobStatus.CompletedWithWarnings;
        job.Progress = summary.Length > 2000 ? summary[..2000] : summary;
        job.LeaseUntilMs = null;
        job.LeaseOwner = null;
        job.LastError = null;
        job.UpdatedAtMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task FailAsync(Guid jobId, string error, TimeSpan? retryDelay = null, CancellationToken cancellationToken = default)
    {
        var job = await db.BackgroundJobs.SingleOrDefaultAsync(x => x.Id == jobId, cancellationToken);
        if (job is null)
        {
            return;
        }

        job.Attempts++;
        job.LastError = error.Length > 4000 ? error[..4000] : error;
        job.LeaseUntilMs = null;
        job.LeaseOwner = null;
        job.UpdatedAtMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

        if (job.Attempts >= job.MaxAttempts)
        {
            job.Status = JobStatus.Dead;
        }
        else
        {
            job.Status = JobStatus.Pending;
            var delay = retryDelay ?? TimeSpan.FromSeconds(Math.Min(300, Math.Pow(2, job.Attempts) * 5));
            job.RunAtMs = job.UpdatedAtMs + (long)delay.TotalMilliseconds;
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task UpdateProgressAsync(Guid jobId, string progress, CancellationToken cancellationToken = default)
    {
        var job = await db.BackgroundJobs.SingleOrDefaultAsync(x => x.Id == jobId, cancellationToken);
        if (job is null)
        {
            return;
        }

        job.Progress = progress.Length > 2000 ? progress[..2000] : progress;
        job.UpdatedAtMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        await db.SaveChangesAsync(cancellationToken);
    }
}
