using System.Text.Json;
using Netfds.Core.Abstractions;
using Netfds.Core.Domain;
using Netfds.Infrastructure.Jobs;

namespace Netfds.Infrastructure.Publishing;

public sealed record PublishRepositoryPayload(Guid RepositoryId, string Trigger);

public sealed class PublishRepositoryJobHandler(IRepositoryPublisher publisher) : IJobHandler
{
    public const string JobType = "publish-repository";
    public string Type => JobType;

    public async Task HandleAsync(BackgroundJob job, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<PublishRepositoryPayload>(job.PayloadJson, new JsonSerializerOptions(JsonSerializerDefaults.Web))
            ?? throw new InvalidOperationException("Publish repository payload is invalid.");
        await publisher.PublishAsync(payload.RepositoryId, payload.Trigger, cancellationToken);
    }
}
