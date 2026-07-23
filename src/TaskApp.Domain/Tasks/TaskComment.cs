using TaskApp.Domain.Common;

namespace TaskApp.Domain.Tasks;

/// <summary>
/// Представляет пользовательский комментарий, прикреплённый к задаче.
/// </summary>
public sealed class TaskComment : Entity
{
    /// <summary>Максимально допустимая длина текста комментария.</summary>
    public const int MaxBodyLength = 4000;

    private TaskComment()
    {
    }

    private TaskComment(Guid taskId, Guid authorId, string body, DateTime now)
    {
        Id = Guid.NewGuid();
        TaskId = taskId;
        AuthorUserId = authorId;
        Body = Validate(body);
        CreatedAt = UpdatedAt = now;
    }

    /// <summary>Возвращает идентификатор комментируемой задачи.</summary>
    public Guid TaskId { get; private set; }

    /// <summary>Возвращает идентификатор автора комментария.</summary>
    public Guid AuthorUserId { get; private set; }

    /// <summary>Возвращает проверенный текст комментария.</summary>
    public string Body { get; private set; } = string.Empty;

    /// <summary>Возвращает время создания в UTC.</summary>
    public DateTime CreatedAt { get; private set; }

    /// <summary>Возвращает время последнего изменения в UTC.</summary>
    public DateTime UpdatedAt { get; private set; }

    /// <summary>
    /// Создаёт комментарий к задаче.
    /// </summary>
    /// <param name="taskId">Идентификатор комментируемой задачи.</param>
    /// <param name="authorId">Идентификатор автора.</param>
    /// <param name="body">Обязательный текст комментария.</param>
    /// <param name="now">Текущее время в UTC.</param>
    /// <returns>Новый комментарий к задаче.</returns>
    public static TaskComment Create(Guid taskId, Guid authorId, string body, DateTime now) =>
        new(taskId, authorId, body, now);

    private static string Validate(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            throw new ArgumentException("Текст комментария обязателен.", nameof(body));
        }

        body = body.Trim();
        if (body.Length > MaxBodyLength)
        {
            throw new ArgumentException(
                $"Текст комментария не может превышать {MaxBodyLength} символов.",
                nameof(body));
        }

        return body;
    }
}
