using TaskApp.Domain.Common;

namespace TaskApp.Domain.Tasks;

/// <summary>Представляет устойчивый маркер единственного deadline-уведомления для версии срока задачи.</summary>
public sealed class DeadlineNotification : Entity
{
    private DeadlineNotification()
    {
    }

    private DeadlineNotification(TaskItem task, int windowMinutes, DateTime now)
    {
        if (task.DueAt is not { } dueAt || task.AssigneeUserId is not { } assigneeUserId)
        {
            throw new DomainException("Для deadline-уведомления необходимы срок и исполнитель.");
        }

        Id = Guid.NewGuid();
        TaskId = task.Id;
        WorkspaceId = task.WorkspaceId;
        DueAt = TruncateToMicroseconds(dueAt);
        WindowMinutes = windowMinutes;
        CreatedAt = now;
        Raise(new TaskDeadlineApproachingDomainEvent(
            Guid.NewGuid(), task.Id, task.WorkspaceId, assigneeUserId, DueAt, windowMinutes, now));
    }

    /// <summary>Возвращает идентификатор задачи.</summary>
    public Guid TaskId { get; private set; }

    /// <summary>Возвращает идентификатор workspace.</summary>
    public Guid WorkspaceId { get; private set; }

    /// <summary>Возвращает версию срока, для которой создано уведомление.</summary>
    public DateTime DueAt { get; private set; }

    /// <summary>Возвращает размер окна приближения в минутах.</summary>
    public int WindowMinutes { get; private set; }

    /// <summary>Возвращает время создания маркера.</summary>
    public DateTime CreatedAt { get; private set; }

    /// <summary>Создаёт маркер и соответствующее доменное событие.</summary>
    public static DeadlineNotification Create(TaskItem task, int windowMinutes, DateTime now) =>
        new(task, windowMinutes, now);

    private static DateTime TruncateToMicroseconds(DateTime value) =>
        new(value.Ticks - value.Ticks % 10, value.Kind);
}
