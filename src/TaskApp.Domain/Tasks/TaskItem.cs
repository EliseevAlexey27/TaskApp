using TaskApp.Domain.Common;

namespace TaskApp.Domain.Tasks;

/// <summary>
/// Определяет состояние задачи в её жизненном цикле.
/// </summary>
public enum TaskItemStatus
{
    /// <summary>Задача готова к началу работы.</summary>
    Todo,
    /// <summary>Задача находится в работе.</summary>
    InProgress,
    /// <summary>Задача завершена.</summary>
    Done,
    /// <summary>Задача отменена и не может быть открыта повторно.</summary>
    Cancelled
}

/// <summary>
/// Определяет бизнес-приоритет задачи.
/// </summary>
public enum TaskPriority
{
    /// <summary>Задача имеет низкий приоритет.</summary>
    Low,
    /// <summary>Задача имеет обычный приоритет.</summary>
    Medium,
    /// <summary>Задача имеет высокий приоритет.</summary>
    High,
    /// <summary>Задача требует критического внимания.</summary>
    Critical
}

/// <summary>
/// Представляет агрегат задачи, принадлежащий одному workspace.
/// </summary>
public sealed class TaskItem : Entity
{
    /// <summary>Максимально допустимая длина названия задачи.</summary>
    public const int MaxTitleLength = 200;

    /// <summary>Максимально допустимая длина описания задачи.</summary>
    public const int MaxDescriptionLength = 4000;

    private TaskItem()
    {
    }

    private TaskItem(
        Guid workspaceId,
        Guid creatorId,
        string title,
        string? description,
        TaskPriority priority,
        DateTime? dueAt,
        DateTime now)
    {
        Id = Guid.NewGuid();
        WorkspaceId = workspaceId;
        CreatedByUserId = creatorId;
        SetDetails(title, description, priority, dueAt, now);
        CreatedAt = now;
    }

    /// <summary>Возвращает идентификатор workspace, которому принадлежит задача.</summary>
    public Guid WorkspaceId { get; private set; }

    /// <summary>Возвращает идентификатор пользователя, создавшего задачу.</summary>
    public Guid CreatedByUserId { get; private set; }

    /// <summary>Возвращает назначенного участника workspace, если он указан.</summary>
    public Guid? AssigneeUserId { get; private set; }

    /// <summary>Возвращает название задачи.</summary>
    public string Title { get; private set; } = string.Empty;

    /// <summary>Возвращает необязательное подробное описание задачи.</summary>
    public string? Description { get; private set; }

    /// <summary>Возвращает текущее состояние жизненного цикла.</summary>
    public TaskItemStatus Status { get; private set; } = TaskItemStatus.Todo;

    /// <summary>Возвращает текущий бизнес-приоритет.</summary>
    public TaskPriority Priority { get; private set; }

    /// <summary>Возвращает необязательный срок выполнения в UTC.</summary>
    public DateTime? DueAt { get; private set; }

    /// <summary>Возвращает время создания в UTC.</summary>
    public DateTime CreatedAt { get; private set; }

    /// <summary>Возвращает время последнего изменения в UTC.</summary>
    public DateTime UpdatedAt { get; private set; }

    /// <summary>
    /// Создаёт задачу в указанном workspace.
    /// </summary>
    /// <param name="workspaceId">Идентификатор workspace-владельца.</param>
    /// <param name="creatorId">Идентификатор пользователя, создающего задачу.</param>
    /// <param name="title">Обязательное название задачи.</param>
    /// <param name="description">Необязательное описание задачи.</param>
    /// <param name="priority">Начальный приоритет задачи.</param>
    /// <param name="dueAt">Необязательный срок выполнения в UTC.</param>
    /// <param name="now">Текущее время в UTC.</param>
    /// <returns>Новый агрегат задачи.</returns>
    public static TaskItem Create(
        Guid workspaceId,
        Guid creatorId,
        string title,
        string? description,
        TaskPriority priority,
        DateTime? dueAt,
        DateTime now) =>
        new(workspaceId, creatorId, title, description, priority, dueAt, now);

    /// <summary>
    /// Обновляет изменяемые сведения о задаче.
    /// </summary>
    /// <param name="title">Новое название задачи.</param>
    /// <param name="description">Новое необязательное описание.</param>
    /// <param name="priority">Новый приоритет.</param>
    /// <param name="dueAt">Новый необязательный срок выполнения в UTC.</param>
    /// <param name="now">Текущее время в UTC.</param>
    public void Update(
        string title,
        string? description,
        TaskPriority priority,
        DateTime? dueAt,
        DateTime now) =>
        SetDetails(title, description, priority, dueAt, now);

    /// <summary>
    /// Назначает задачу участнику workspace или снимает назначение.
    /// </summary>
    /// <param name="userId">Идентификатор участника или <see langword="null"/> для снятия назначения.</param>
    /// <param name="now">Текущее время в UTC.</param>
    public void Assign(Guid? userId, DateTime now)
    {
        if (AssigneeUserId == userId)
        {
            return;
        }

        AssigneeUserId = userId;
        UpdatedAt = now;
        if (userId is { } assigneeUserId)
        {
            Raise(new TaskAssignedDomainEvent(Guid.NewGuid(), Id, WorkspaceId, assigneeUserId, now));
        }
    }

    /// <summary>
    /// Изменяет статус задачи с проверкой допустимости перехода жизненного цикла.
    /// </summary>
    /// <param name="status">Запрашиваемый статус.</param>
    /// <param name="now">Текущее время в UTC.</param>
    /// <exception cref="DomainException">Возникает, если запрашиваемый переход запрещён.</exception>
    public void ChangeStatus(TaskItemStatus status, DateTime now)
    {
        if (Status == TaskItemStatus.Cancelled && status != TaskItemStatus.Cancelled)
        {
            throw new DomainException("Отменённую задачу нельзя открыть повторно.");
        }

        if (Status == TaskItemStatus.Done && status == TaskItemStatus.InProgress)
        {
            throw new DomainException("Завершённую задачу нельзя напрямую вернуть в работу.");
        }

        Status = status;
        UpdatedAt = now;
    }

    private void SetDetails(
        string title,
        string? description,
        TaskPriority priority,
        DateTime? dueAt,
        DateTime now)
    {
        if (string.IsNullOrWhiteSpace(title))
        {
            throw new ArgumentException("Название задачи обязательно.", nameof(title));
        }

        title = title.Trim();
        if (title.Length > MaxTitleLength)
        {
            throw new ArgumentException(
                $"Название задачи не может превышать {MaxTitleLength} символов.",
                nameof(title));
        }

        if (description?.Length > MaxDescriptionLength)
        {
            throw new ArgumentException(
                $"Описание не может превышать {MaxDescriptionLength} символов.",
                nameof(description));
        }

        Title = title;
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        Priority = priority;
        DueAt = dueAt;
        UpdatedAt = now;
    }
}
