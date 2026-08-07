using TaskApp.Application.Tasks;
using TaskApp.Domain.Tasks;
using TaskApp.Domain.Users;
using TaskApp.Domain.Workspaces;

namespace TaskApp.Application.Common;

/// <summary>
/// Предоставляет use cases текущее время в UTC.
/// </summary>
public interface IClock
{
    /// <summary>Возвращает текущее время в UTC.</summary>
    DateTime UtcNow { get; }
}

/// <summary>
/// Предоставляет аутентифицированного пользователя без зависимости Application от HTTP.
/// </summary>
public interface ICurrentUser
{
    /// <summary>Возвращает признак наличия аутентифицированного пользователя в запросе.</summary>
    bool IsAuthenticated { get; }

    /// <summary>Возвращает идентификатор аутентифицированного пользователя или пустой идентификатор.</summary>
    Guid UserId { get; }
}

/// <summary>
/// Хеширует и проверяет пароли алгоритмом, предоставленным Infrastructure.
/// </summary>
public interface IPasswordService
{
    /// <summary>
    /// Создаёт безопасный хеш пароля.
    /// </summary>
    /// <param name="password">Исходный пароль.</param>
    /// <returns>Закодированный хеш пароля.</returns>
    string Hash(string password);

    /// <summary>
    /// Проверяет исходный пароль по сохранённому хешу.
    /// </summary>
    /// <param name="hash">Сохранённый хеш пароля.</param>
    /// <param name="password">Переданный исходный пароль.</param>
    /// <returns><see langword="true"/>, если пароль корректен.</returns>
    bool Verify(string hash, string password);
}

/// <summary>
/// Создаёт JWT access tokens и криптографически стойкие refresh tokens.
/// </summary>
public interface ITokenService
{
    /// <summary>
    /// Создаёт подписанный access token пользователя.
    /// </summary>
    /// <param name="user">Аутентифицированный пользователь.</param>
    /// <returns>Сериализованный access token.</returns>
    string CreateAccessToken(User user);

    /// <summary>
    /// Создаёт секрет refresh token вместе с хешем и сроком действия.
    /// </summary>
    /// <returns>Исходный токен, безопасный для хранения хеш и время истечения в UTC.</returns>
    (string RawToken, string Hash, DateTime ExpiresAt) CreateRefreshToken();

    /// <summary>
    /// Вычисляет сохраняемый хеш секретного токена.
    /// </summary>
    /// <param name="rawToken">Исходный секретный токен.</param>
    /// <returns>Хеш токена.</returns>
    string HashToken(string rawToken);
}

/// <summary>
/// Фиксирует изменения, выполненные в рамках use case.
/// </summary>
public interface IUnitOfWork
{
    /// <summary>
    /// Атомарно сохраняет все ожидающие изменения.
    /// </summary>
    /// <param name="ct">Токен отмены операции.</param>
    Task SaveChangesAsync(CancellationToken ct);
}

/// <summary>
/// Предоставляет операции хранения пользователей.
/// </summary>
public interface IUserRepository
{
    /// <summary>Возвращает пользователя по идентификатору.</summary>
    /// <param name="id">Идентификатор пользователя.</param>
    /// <param name="ct">Токен отмены операции.</param>
    /// <returns>Пользователь или <see langword="null"/>, если он не найден.</returns>
    Task<User?> GetByIdAsync(Guid id, CancellationToken ct);

    /// <summary>Возвращает пользователя по нормализованному email.</summary>
    /// <param name="normalizedEmail">Нормализованный email.</param>
    /// <param name="ct">Токен отмены операции.</param>
    /// <returns>Пользователь или <see langword="null"/>, если он не найден.</returns>
    Task<User?> GetByEmailAsync(string normalizedEmail, CancellationToken ct);

    /// <summary>Добавляет нового пользователя в сессию хранения.</summary>
    /// <param name="user">Добавляемый пользователь.</param>
    /// <param name="ct">Токен отмены операции.</param>
    Task AddAsync(User user, CancellationToken ct);

    /// <summary>Подсчитывает всех зарегистрированных пользователей.</summary>
    /// <param name="ct">Токен отмены операции.</param>
    /// <returns>Общее количество пользователей.</returns>
    Task<int> CountAsync(CancellationToken ct);
}

/// <summary>
/// Предоставляет операции хранения агрегатов workspace.
/// </summary>
public interface IWorkspaceRepository
{
    /// <summary>Возвращает workspace и его участников по идентификатору.</summary>
    /// <param name="id">Идентификатор workspace.</param>
    /// <param name="ct">Токен отмены операции.</param>
    /// <returns>Workspace или <see langword="null"/>, если он не найден.</returns>
    Task<Workspace?> GetByIdAsync(Guid id, CancellationToken ct);

    /// <summary>Возвращает все workspace, доступные пользователю.</summary>
    /// <param name="userId">Идентификатор пользователя-участника.</param>
    /// <param name="ct">Токен отмены операции.</param>
    /// <returns>Workspace пользователя.</returns>
    Task<IReadOnlyList<Workspace>> GetForUserAsync(Guid userId, CancellationToken ct);

    /// <summary>Добавляет агрегат workspace в сессию хранения.</summary>
    /// <param name="workspace">Добавляемый workspace.</param>
    /// <param name="ct">Токен отмены операции.</param>
    Task AddAsync(Workspace workspace, CancellationToken ct);

    /// <summary>Удаляет агрегат workspace.</summary>
    /// <param name="workspace">Удаляемый workspace.</param>
    void Remove(Workspace workspace);

    /// <summary>Подсчитывает все workspace.</summary>
    /// <param name="ct">Токен отмены операции.</param>
    /// <returns>Общее количество workspace.</returns>
    Task<int> CountAsync(CancellationToken ct);
}

/// <summary>
/// Предоставляет операции хранения приглашений в workspace.
/// </summary>
public interface IInvitationRepository
{
    /// <summary>Проверяет наличие непросроченного ожидающего приглашения для email.</summary>
    /// <param name="workspaceId">Идентификатор целевого workspace.</param>
    /// <param name="normalizedEmail">Нормализованный email приглашённого пользователя.</param>
    /// <param name="now">Текущее время в UTC.</param>
    /// <param name="ct">Токен отмены операции.</param>
    /// <returns><see langword="true"/>, если подходящее приглашение существует.</returns>
    Task<bool> HasPendingAsync(Guid workspaceId, string normalizedEmail, DateTime now, CancellationToken ct);

    /// <summary>Возвращает приглашение по хешу секретного токена.</summary>
    /// <param name="hash">Хеш токена.</param>
    /// <param name="ct">Токен отмены операции.</param>
    /// <returns>Приглашение или <see langword="null"/>, если оно не найдено.</returns>
    Task<WorkspaceInvitation?> GetByTokenHashAsync(string hash, CancellationToken ct);

    /// <summary>Добавляет приглашение в сессию хранения.</summary>
    /// <param name="invitation">Добавляемое приглашение.</param>
    /// <param name="ct">Токен отмены операции.</param>
    Task AddAsync(WorkspaceInvitation invitation, CancellationToken ct);
}

/// <summary>
/// Предоставляет операции хранения и поиска задач.
/// </summary>
public interface ITaskRepository
{
    /// <summary>Возвращает задачу по идентификатору.</summary>
    /// <param name="id">Идентификатор задачи.</param>
    /// <param name="ct">Токен отмены операции.</param>
    /// <returns>Задача или <see langword="null"/>, если она не найдена.</returns>
    Task<TaskItem?> GetByIdAsync(Guid id, CancellationToken ct);

    /// <summary>Ищет задачи в workspace с пагинацией и фильтрами.</summary>
    /// <param name="workspaceId">Идентификатор workspace-владельца.</param>
    /// <param name="search">Критерии поиска.</param>
    /// <param name="ct">Токен отмены операции.</param>
    /// <returns>Страница подходящих задач.</returns>
    Task<PagedResult<TaskItem>> SearchAsync(Guid workspaceId, TaskSearch search, CancellationToken ct);

    /// <summary>Добавляет задачу в сессию хранения.</summary>
    /// <param name="item">Добавляемая задача.</param>
    /// <param name="ct">Токен отмены операции.</param>
    Task AddAsync(TaskItem item, CancellationToken ct);

    /// <summary>Удаляет задачу.</summary>
    /// <param name="item">Удаляемая задача.</param>
    void Remove(TaskItem item);

    /// <summary>Подсчитывает все задачи.</summary>
    /// <param name="ct">Токен отмены операции.</param>
    /// <returns>Общее количество задач.</returns>
    Task<int> CountAsync(CancellationToken ct);

    /// <summary>Возвращает назначенные незавершённые задачи со сроком в заданном окне.</summary>
    Task<IReadOnlyList<TaskItem>> GetDeadlinesAsync(DateTime from, DateTime until, CancellationToken ct);
}

/// <summary>Предоставляет необязательный распределённый кеш чтения задач.</summary>
public interface ITaskReadCache
{
    /// <summary>Возвращает закешированную задачу либо отсутствие значения.</summary>
    Task<TaskDto?> GetTaskAsync(Guid workspaceId, Guid taskId, CancellationToken ct);

    /// <summary>Сохраняет задачу в кеше.</summary>
    Task SetTaskAsync(Guid workspaceId, TaskDto task, CancellationToken ct);

    /// <summary>Возвращает закешированную страницу поиска либо отсутствие значения.</summary>
    Task<PagedResult<TaskDto>?> GetSearchAsync(Guid workspaceId, TaskSearch search, CancellationToken ct);

    /// <summary>Сохраняет страницу поиска в кеше.</summary>
    Task SetSearchAsync(Guid workspaceId, TaskSearch search, PagedResult<TaskDto> page, CancellationToken ct);

    /// <summary>Аннулирует все кешированные чтения workspace.</summary>
    Task InvalidateWorkspaceAsync(Guid workspaceId, CancellationToken ct);
}

/// <summary>Создаёт дедуплицированные deadline-события в одной транзакции PostgreSQL.</summary>
public interface IDeadlineNotificationService
{
    /// <summary>Проверяет ближайшие сроки и возвращает число новых событий.</summary>
    Task<int> CreateApproachingEventsAsync(DateTime now, TimeSpan window, CancellationToken ct);
}

/// <summary>
/// Предоставляет операции хранения комментариев к задачам.
/// </summary>
public interface ICommentRepository
{
    /// <summary>Возвращает комментарий по идентификатору.</summary>
    /// <param name="id">Идентификатор комментария.</param>
    /// <param name="ct">Токен отмены операции.</param>
    /// <returns>Комментарий или <see langword="null"/>, если он не найден.</returns>
    Task<TaskComment?> GetByIdAsync(Guid id, CancellationToken ct);

    /// <summary>Возвращает комментарии задачи в порядке создания.</summary>
    /// <param name="taskId">Идентификатор задачи.</param>
    /// <param name="ct">Токен отмены операции.</param>
    /// <returns>Комментарии задачи.</returns>
    Task<IReadOnlyList<TaskComment>> GetForTaskAsync(Guid taskId, CancellationToken ct);

    /// <summary>Добавляет комментарий в сессию хранения.</summary>
    /// <param name="comment">Добавляемый комментарий.</param>
    /// <param name="ct">Токен отмены операции.</param>
    Task AddAsync(TaskComment comment, CancellationToken ct);

    /// <summary>Удаляет комментарий.</summary>
    /// <param name="comment">Удаляемый комментарий.</param>
    void Remove(TaskComment comment);
}

/// <summary>
/// Предоставляет операции хранения refresh tokens.
/// </summary>
public interface IRefreshTokenRepository
{
    /// <summary>Возвращает refresh token по хешу.</summary>
    /// <param name="hash">Хеш токена.</param>
    /// <param name="ct">Токен отмены операции.</param>
    /// <returns>Запись токена или <see langword="null"/>, если она не найдена.</returns>
    Task<RefreshToken?> GetByHashAsync(string hash, CancellationToken ct);

    /// <summary>Добавляет запись refresh token в сессию хранения.</summary>
    /// <param name="token">Добавляемая запись токена.</param>
    /// <param name="ct">Токен отмены операции.</param>
    Task AddAsync(RefreshToken token, CancellationToken ct);
}

/// <summary>
/// Описывает критерии пагинации, фильтрации и сортировки задач workspace.
/// </summary>
/// <param name="Page">Номер страницы, начиная с единицы.</param>
/// <param name="PageSize">Запрашиваемое количество элементов на странице.</param>
/// <param name="Search">Необязательный текст поиска по названию или описанию.</param>
/// <param name="Status">Необязательный фильтр по статусу задачи.</param>
/// <param name="Priority">Необязательный фильтр по приоритету задачи.</param>
/// <param name="AssigneeId">Необязательный фильтр по исполнителю.</param>
/// <param name="DueFrom">Необязательная включительная нижняя граница срока в UTC.</param>
/// <param name="DueTo">Необязательная включительная верхняя граница срока в UTC.</param>
/// <param name="Sort">Поддерживаемое выражение сортировки.</param>
public sealed record TaskSearch(
    int Page = 1,
    int PageSize = 20,
    string? Search = null,
    TaskItemStatus? Status = null,
    TaskPriority? Priority = null,
    Guid? AssigneeId = null,
    DateTime? DueFrom = null,
    DateTime? DueTo = null,
    string Sort = "created-desc");

/// <summary>
/// Представляет одну страницу большего набора результатов.
/// </summary>
/// <typeparam name="T">Тип элемента.</typeparam>
/// <param name="Items">Элементы текущей страницы.</param>
/// <param name="Page">Номер страницы, начиная с единицы.</param>
/// <param name="PageSize">Запрошенный размер страницы.</param>
/// <param name="TotalCount">Общее количество подходящих элементов.</param>
public sealed record PagedResult<T>(IReadOnlyList<T> Items, int Page, int PageSize, int TotalCount);
