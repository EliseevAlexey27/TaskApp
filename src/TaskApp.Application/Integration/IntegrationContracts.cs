namespace TaskApp.Application.Integration;

/// <summary>Определяет общие метаданные версионированного сообщения интеграции.</summary>
public interface IIntegrationEventV1
{
    /// <summary>Возвращает уникальный идентификатор сообщения.</summary>
    Guid EventId { get; }

    /// <summary>Возвращает идентификатор workspace.</summary>
    Guid WorkspaceId { get; }

    /// <summary>Возвращает время возникновения события в UTC.</summary>
    DateTime OccurredAt { get; }
}

/// <summary>Сообщает о создании приглашения, не раскрывая одноразовый токен.</summary>
public sealed record WorkspaceInvitationCreatedV1(
    Guid EventId,
    Guid InvitationId,
    Guid WorkspaceId,
    string InvitedEmail,
    DateTime ExpiresAt,
    DateTime OccurredAt) : IIntegrationEventV1;

/// <summary>Сообщает о назначении задачи исполнителю без передачи секретов.</summary>
public sealed record TaskAssignedV1(
    Guid EventId,
    Guid TaskId,
    Guid WorkspaceId,
    Guid AssigneeUserId,
    DateTime OccurredAt) : IIntegrationEventV1;

/// <summary>Сообщает о приближении срока назначенной задачи без передачи секретов.</summary>
public sealed record TaskDeadlineApproachingV1(
    Guid EventId,
    Guid TaskId,
    Guid WorkspaceId,
    Guid AssigneeUserId,
    DateTime DueAt,
    int WindowMinutes,
    DateTime OccurredAt) : IIntegrationEventV1;
