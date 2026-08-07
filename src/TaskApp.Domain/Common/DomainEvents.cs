namespace TaskApp.Domain.Common;

/// <summary>Представляет факт предметной области, сохраняемый через Transactional Outbox.</summary>
public interface IDomainEvent
{
    /// <summary>Возвращает стабильный идентификатор события.</summary>
    Guid EventId { get; }

    /// <summary>Возвращает время возникновения события в UTC.</summary>
    DateTime OccurredAt { get; }
}

/// <summary>Фиксирует создание приглашения без передачи одноразового токена или иных секретов.</summary>
/// <param name="EventId">Идентификатор события.</param>
/// <param name="InvitationId">Идентификатор приглашения.</param>
/// <param name="WorkspaceId">Идентификатор workspace.</param>
/// <param name="InvitedEmail">Email адресата.</param>
/// <param name="ExpiresAt">Время истечения приглашения.</param>
/// <param name="OccurredAt">Время события.</param>
public sealed record WorkspaceInvitationCreatedDomainEvent(
    Guid EventId,
    Guid InvitationId,
    Guid WorkspaceId,
    string InvitedEmail,
    DateTime ExpiresAt,
    DateTime OccurredAt) : IDomainEvent;

/// <summary>Фиксирует назначение задачи участнику.</summary>
/// <param name="EventId">Идентификатор события.</param>
/// <param name="TaskId">Идентификатор задачи.</param>
/// <param name="WorkspaceId">Идентификатор workspace.</param>
/// <param name="AssigneeUserId">Идентификатор исполнителя.</param>
/// <param name="OccurredAt">Время события.</param>
public sealed record TaskAssignedDomainEvent(
    Guid EventId,
    Guid TaskId,
    Guid WorkspaceId,
    Guid AssigneeUserId,
    DateTime OccurredAt) : IDomainEvent;

/// <summary>Фиксирует приближение срока задачи в заданном окне.</summary>
/// <param name="EventId">Идентификатор события.</param>
/// <param name="TaskId">Идентификатор задачи.</param>
/// <param name="WorkspaceId">Идентификатор workspace.</param>
/// <param name="AssigneeUserId">Идентификатор исполнителя.</param>
/// <param name="DueAt">Срок задачи.</param>
/// <param name="WindowMinutes">Размер окна уведомления.</param>
/// <param name="OccurredAt">Время события.</param>
public sealed record TaskDeadlineApproachingDomainEvent(
    Guid EventId,
    Guid TaskId,
    Guid WorkspaceId,
    Guid AssigneeUserId,
    DateTime DueAt,
    int WindowMinutes,
    DateTime OccurredAt) : IDomainEvent;
