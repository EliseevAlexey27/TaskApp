using TaskApp.Application.Common;
using TaskApp.Application.Tasks;
using TaskApp.Domain.Tasks;
using TaskApp.Domain.Workspaces;

namespace TaskApp.UnitTests;

/// <summary>
/// Проверяет use case создания задачи с изолированными тестовыми реализациями внешних зависимостей.
/// </summary>
public sealed class CreateTaskHandlerTests
{
    /// <summary>Проверяет запрет назначения исполнителя, который не состоит в workspace.</summary>
    [Fact]
    public async Task Rejects_assignee_from_another_workspace()
    {
        // Подготовка агрегата и наблюдаемых заглушек репозитория и Unit of Work.
        var ownerId = Guid.NewGuid();
        var outsiderId = Guid.NewGuid();
        var workspace = Workspace.Create("Team", ownerId, DateTime.UtcNow);
        var tasks = new TaskRepositoryStub();
        var unitOfWork = new UnitOfWorkStub();
        var handler = CreateHandler(ownerId, workspace, tasks, unitOfWork);

        // Выполнение команды с посторонним пользователем в роли исполнителя.
        var result = await handler.Handle(
            new CreateTaskCommand(
                workspace.Id,
                "Task",
                Description: null,
                TaskPriority.Medium,
                DueAt: null,
                outsiderId),
            CancellationToken.None);

        // Ошибка должна возникнуть до добавления задачи и сохранения изменений.
        Assert.False(result.IsSuccess);
        Assert.Equal("task.invalid_assignee", result.Error?.Code);
        Assert.Empty(tasks.Items);
        Assert.Equal(0, unitOfWork.SaveChangesCalls);
    }

    /// <summary>Проверяет сохранение задачи, назначенной участнику workspace.</summary>
    [Fact]
    public async Task Persists_task_for_workspace_member()
    {
        // Подготовка корректного участника и обработчика.
        var ownerId = Guid.NewGuid();
        var workspace = Workspace.Create("Team", ownerId, DateTime.UtcNow);
        var tasks = new TaskRepositoryStub();
        var unitOfWork = new UnitOfWorkStub();
        var handler = CreateHandler(ownerId, workspace, tasks, unitOfWork);

        // Выполнение корректной команды.
        var result = await handler.Handle(
            new CreateTaskCommand(
                workspace.Id,
                "Task",
                Description: null,
                TaskPriority.High,
                DueAt: null,
                ownerId),
            CancellationToken.None);

        // Задача добавлена, а Unit of Work сохранён ровно один раз.
        Assert.True(result.IsSuccess);
        Assert.Single(tasks.Items);
        Assert.Equal(1, unitOfWork.SaveChangesCalls);
    }

    // Собирает тестируемый handler без DI-контейнера и реальной инфраструктуры.
    private static CreateTaskHandler CreateHandler(
        Guid userId,
        Workspace workspace,
        TaskRepositoryStub tasks,
        UnitOfWorkStub unitOfWork) =>
        new(
            new CurrentUserStub(userId),
            new WorkspaceRepositoryStub(workspace),
            tasks,
            unitOfWork,
            new ClockStub(),
            new TaskCacheStub());

    // Имитирует аутентифицированного пользователя текущего запроса.
    private sealed record CurrentUserStub(Guid UserId) : ICurrentUser
    {
        public bool IsAuthenticated => true;
    }

    // Возвращает фиксированное UTC-время для воспроизводимости теста.
    private sealed class ClockStub : IClock
    {
        public DateTime UtcNow => new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    }

    // Считает вызовы сохранения, чтобы тест мог проверить транзакционное поведение handler.
    private sealed class UnitOfWorkStub : IUnitOfWork
    {
        public int SaveChangesCalls { get; private set; }

        public Task SaveChangesAsync(CancellationToken ct)
        {
            SaveChangesCalls++;
            return Task.CompletedTask;
        }
    }

    // Возвращает только подготовленный агрегат workspace; остальные операции этому тесту не нужны.
    private sealed class WorkspaceRepositoryStub(Workspace workspace) : IWorkspaceRepository
    {
        public Task<Workspace?> GetByIdAsync(Guid id, CancellationToken ct) =>
            Task.FromResult<Workspace?>(id == workspace.Id ? workspace : null);

        public Task<IReadOnlyList<Workspace>> GetForUserAsync(Guid userId, CancellationToken ct) =>
            throw new NotImplementedException();

        public Task AddAsync(Workspace value, CancellationToken ct) =>
            throw new NotImplementedException();

        public void Remove(Workspace value) => throw new NotImplementedException();

        public Task<int> CountAsync(CancellationToken ct) => throw new NotImplementedException();
    }

    // Сохраняет добавленные задачи в памяти и позволяет проверить побочный эффект handler.
    private sealed class TaskRepositoryStub : ITaskRepository
    {
        public List<TaskItem> Items { get; } = [];

        public Task AddAsync(TaskItem item, CancellationToken ct)
        {
            Items.Add(item);
            return Task.CompletedTask;
        }

        public Task<TaskItem?> GetByIdAsync(Guid id, CancellationToken ct) =>
            throw new NotImplementedException();

        public Task<PagedResult<TaskItem>> SearchAsync(
            Guid workspaceId,
            TaskSearch search,
            CancellationToken ct) =>
            throw new NotImplementedException();

        public void Remove(TaskItem item) => throw new NotImplementedException();

        public Task<int> CountAsync(CancellationToken ct) => throw new NotImplementedException();

        public Task<IReadOnlyList<TaskItem>> GetDeadlinesAsync(DateTime from, DateTime until, CancellationToken ct) =>
            throw new NotImplementedException();
    }

    // Имитирует доступный кеш и позволяет handler проверить явную invalidation без Redis.
    private sealed class TaskCacheStub : ITaskReadCache
    {
        public Task<TaskDto?> GetTaskAsync(Guid workspaceId, Guid taskId, CancellationToken ct) => Task.FromResult<TaskDto?>(null);
        public Task SetTaskAsync(Guid workspaceId, TaskDto task, CancellationToken ct) => Task.CompletedTask;
        public Task<PagedResult<TaskDto>?> GetSearchAsync(Guid workspaceId, TaskSearch search, CancellationToken ct) =>
            Task.FromResult<PagedResult<TaskDto>?>(null);
        public Task SetSearchAsync(Guid workspaceId, TaskSearch search, PagedResult<TaskDto> page, CancellationToken ct) =>
            Task.CompletedTask;
        public Task InvalidateWorkspaceAsync(Guid workspaceId, CancellationToken ct) => Task.CompletedTask;
    }
}
