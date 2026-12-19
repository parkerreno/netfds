using Microsoft.EntityFrameworkCore;
using Netfds.Core.Domain;
using Netfds.Infrastructure.Data;
using Netfds.Infrastructure.Jobs;

namespace netfds.Core.Tests;

public sealed class JobQueueTests
{
    [Fact]
    public async Task CompleteAsyncPreservesCompletedWithWarnings()
    {
        var root = Path.Combine(Path.GetTempPath(), $"netfds-jobs-{Guid.CreateVersion7():N}");
        Directory.CreateDirectory(root);
        try
        {
            var options = new DbContextOptionsBuilder<NetfdsDbContext>()
                .UseSqlite($"Data Source={Path.Combine(root, "test.db")}")
                .Options;
            await using var db = new NetfdsDbContext(options);
            await db.Database.EnsureCreatedAsync();
            var job = new BackgroundJob { Type = "github-release", Status = JobStatus.Running };
            db.BackgroundJobs.Add(job);
            await db.SaveChangesAsync();

            var queue = new JobQueue(db);
            await queue.CompleteWithWarningsAsync(job.Id, "Imported 0, skipped 1 (asset too large).");
            await queue.CompleteAsync(job.Id);

            var saved = await db.BackgroundJobs.AsNoTracking().SingleAsync(x => x.Id == job.Id);
            Assert.Equal(JobStatus.CompletedWithWarnings, saved.Status);
            Assert.Equal("Imported 0, skipped 1 (asset too large).", saved.Progress);
        }
        finally
        {
            try
            {
                Directory.Delete(root, recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }
}
