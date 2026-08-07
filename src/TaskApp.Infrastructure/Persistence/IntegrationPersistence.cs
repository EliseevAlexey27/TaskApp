using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using TaskApp.Application.Integration;
using TaskApp.Domain.Common;
using TaskApp.Domain.Tasks;

namespace TaskApp.Infrastructure.Persistence;

public sealed class OutboxMessage
{
    public Guid Id { get; set; }
    public Guid WorkspaceId { get; set; }
    public string EventType { get; set; } = string.Empty;
    public string Payload { get; set; } = string.Empty;
    public DateTime OccurredAt { get; set; }
    public DateTime? ProcessedAt { get; set; }
    public DateTime NextAttemptAt { get; set; }
    public int RetryCount { get; set; }
    public string? Error { get; set; }
}

public sealed class InboxMessage
{
    public Guid EventId { get; set; }
    public string Channel { get; set; } = string.Empty;
    public string EventType { get; set; } = string.Empty;
    public DateTime ReceivedAt { get; set; }
    public DateTime? ProcessedAt { get; set; }
    public int AttemptCount { get; set; }
    public string? Error { get; set; }
}

internal static class OutboxMessageFactory
{
    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);

    public static OutboxMessage Create(IDomainEvent domainEvent)
    {
        var contract = Map(domainEvent);
        return new OutboxMessage
        {
            Id = contract.EventId,
            WorkspaceId = contract.WorkspaceId,
            EventType = contract.GetType().Name,
            Payload = JsonSerializer.Serialize(contract, contract.GetType(), _json),
            OccurredAt = contract.OccurredAt,
            NextAttemptAt = contract.OccurredAt
        };
    }

    private static IIntegrationEventV1 Map(IDomainEvent domainEvent) => domainEvent switch
    {
        WorkspaceInvitationCreatedDomainEvent e => new WorkspaceInvitationCreatedV1(
            e.EventId, e.InvitationId, e.WorkspaceId, e.InvitedEmail, e.ExpiresAt, e.OccurredAt),
        TaskAssignedDomainEvent e => new TaskAssignedV1(
            e.EventId, e.TaskId, e.WorkspaceId, e.AssigneeUserId, e.OccurredAt),
        TaskDeadlineApproachingDomainEvent e => new TaskDeadlineApproachingV1(
            e.EventId, e.TaskId, e.WorkspaceId, e.AssigneeUserId, e.DueAt, e.WindowMinutes, e.OccurredAt),
        _ => throw new InvalidOperationException($"Неизвестное доменное событие {domainEvent.GetType().Name}.")
    };
}

public sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> b)
    {
        b.ToTable("outbox_messages");
        b.HasKey(x => x.Id);
        b.Property(x => x.EventType).HasMaxLength(200).IsRequired();
        b.Property(x => x.Payload).HasColumnType("jsonb").IsRequired();
        b.Property(x => x.Error).HasMaxLength(4000);
        b.HasIndex(x => x.OccurredAt).HasFilter("\"ProcessedAt\" IS NULL");
        b.HasIndex(x => x.NextAttemptAt).HasFilter("\"ProcessedAt\" IS NULL");
    }
}

public sealed class InboxMessageConfiguration : IEntityTypeConfiguration<InboxMessage>
{
    public void Configure(EntityTypeBuilder<InboxMessage> b)
    {
        b.ToTable("inbox_messages");
        b.HasKey(x => new { x.EventId, x.Channel });
        b.Property(x => x.Channel).HasMaxLength(50).IsRequired();
        b.Property(x => x.EventType).HasMaxLength(200).IsRequired();
        b.Property(x => x.Error).HasMaxLength(4000);
        b.HasIndex(x => x.ProcessedAt);
    }
}

public sealed class DeadlineNotificationConfiguration : IEntityTypeConfiguration<DeadlineNotification>
{
    public void Configure(EntityTypeBuilder<DeadlineNotification> b)
    {
        b.ToTable("deadline_notifications");
        b.HasKey(x => x.Id);
        b.HasIndex(x => new { x.TaskId, x.DueAt, x.WindowMinutes }).IsUnique();
        b.HasOne<TaskItem>().WithMany().HasForeignKey(x => x.TaskId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => x.WorkspaceId);
    }
}
