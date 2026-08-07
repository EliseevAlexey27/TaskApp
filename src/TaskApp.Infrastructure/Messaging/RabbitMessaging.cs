using System.Text.Json;
using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TaskApp.Application.Integration;
using TaskApp.Infrastructure.Notifications;
using TaskApp.Infrastructure.Persistence;

namespace TaskApp.Infrastructure.Messaging;

public sealed class RabbitOptions
{
    public const string SectionName = "RabbitMq";
    public string ConnectionString { get; set; } = "amqp://guest:guest@localhost:5672";
    public int MaxRetries { get; set; } = 3;
    public int RetryDelayMilliseconds { get; set; } = 5000;
    public bool PublisherEnabled { get; set; } = true;
}

public static class RabbitTopology
{
    public const string NotifierQueue = "taskapp-notifier-v1";
    public const string NotifierErrorQueue = "taskapp-notifier-v1_error";
}

public sealed class OutboxPublisher(
    IServiceScopeFactory scopeFactory,
    IBus bus,
    ILogger<OutboxPublisher> logger) : BackgroundService
{
    private static readonly Action<ILogger, Exception?> _publisherUnavailable = LoggerMessage.Define(
        LogLevel.Warning,
        new EventId(4001, nameof(OutboxPublisher)),
        "MassTransit publisher временно недоступен; сообщения остаются в PostgreSQL Outbox.");

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var published = await PublishBatchAsync(stoppingToken);
                if (published == 0)
                {
                    await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                _publisherUnavailable(logger, exception);
                await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
            }
        }
    }

    public async Task<int> PublishBatchAsync(CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var now = DateTime.UtcNow;
        var messages = await db.OutboxMessages
            .FromSqlInterpolated($"SELECT * FROM outbox_messages WHERE \"ProcessedAt\" IS NULL AND \"NextAttemptAt\" <= {now} ORDER BY \"OccurredAt\" FOR UPDATE SKIP LOCKED LIMIT 50")
            .ToListAsync(ct);
        if (messages.Count == 0)
        {
            await transaction.CommitAsync(ct);
            return 0;
        }

        foreach (var message in messages)
        {
            try
            {
                var integrationEvent = IntegrationEventSerializer.Deserialize(message.EventType, message.Payload);
                await bus.Publish(
                    integrationEvent,
                    integrationEvent.GetType(),
                    context =>
                    {
                        context.MessageId = message.Id;
                        context.CorrelationId = message.Id;
                    },
                    ct);
                message.ProcessedAt = now;
                message.Error = null;
            }
            catch (Exception exception)
            {
                message.RetryCount++;
                message.NextAttemptAt = now.AddSeconds(Math.Min(60, Math.Pow(2, message.RetryCount)));
                message.Error = exception.Message[..Math.Min(exception.Message.Length, 4000)];
            }
        }

        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return messages.Count(message => message.ProcessedAt is not null);
    }
}

public abstract class NotificationConsumer<T>(NotificationDispatcher dispatcher) : IConsumer<T>
    where T : class, IIntegrationEventV1
{
    public Task Consume(ConsumeContext<T> context) =>
        dispatcher.DispatchAsync(context.Message, context.CancellationToken);
}

public sealed class WorkspaceInvitationCreatedConsumer(NotificationDispatcher dispatcher)
    : NotificationConsumer<WorkspaceInvitationCreatedV1>(dispatcher);

public sealed class TaskAssignedConsumer(NotificationDispatcher dispatcher)
    : NotificationConsumer<TaskAssignedV1>(dispatcher);

public sealed class TaskDeadlineApproachingConsumer(NotificationDispatcher dispatcher)
    : NotificationConsumer<TaskDeadlineApproachingV1>(dispatcher);

internal static class IntegrationEventSerializer
{
    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);

    public static IIntegrationEventV1 Deserialize(string eventType, string payload) => eventType switch
    {
        nameof(WorkspaceInvitationCreatedV1) => JsonSerializer.Deserialize<WorkspaceInvitationCreatedV1>(payload, _json)!,
        nameof(TaskAssignedV1) => JsonSerializer.Deserialize<TaskAssignedV1>(payload, _json)!,
        nameof(TaskDeadlineApproachingV1) => JsonSerializer.Deserialize<TaskDeadlineApproachingV1>(payload, _json)!,
        _ => throw new InvalidOperationException($"Неподдерживаемый контракт {eventType}.")
    };
}
