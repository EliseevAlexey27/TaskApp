using TaskApp.Application.Common;
using TaskApp.Application.Workspaces;
using TaskApp.Domain.Workspaces;

namespace TaskApp.UnitTests;

/// <summary>
/// Проверяет use case создания workspace без HTTP API, EF Core и PostgreSQL.
/// </summary>
public sealed class CreateWorkspaceHandlerTests
{
    private static readonly DateTime _now = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    /// <summary>Проверяет отказ в создании workspace для анонимного пользователя.</summary>
    [Fact]
    public async Task Rejects_anonymous_user()
    {
        // Подготовка handler с неаутентифицированным пользователем.
        var workspaces = new WorkspaceRepositoryStub();
        var unitOfWork = new UnitOfWorkStub();
        var handler = new CreateWorkspaceHandler(
            new CurrentUserStub(IsAuthenticated: false, Guid.Empty),
            workspaces,
            unitOfWork,
            new ClockStub(_now));

        // Выполнение команды.
        var result = await handler.Handle(new CreateWorkspaceCommand("Team"), CancellationToken.None);

        // Ошибка возникает до создания агрегата и сохранения изменений.
        Assert.False(result.IsSuccess);
        Assert.Equal(ErrorType.Unauthorized, result.Error?.Type);
        Assert.Equal("auth.unauthorized", result.Error?.Code);
        Assert.Null(workspaces.AddedWorkspace);
        Assert.Equal(0, unitOfWork.SaveChangesCalls);
    }

    /// <summary>Проверяет создание workspace и автоматическое назначение создателя владельцем.</summary>
    [Fact]
    public async Task Creates_workspace_for_authenticated_user()
    {
        // Подготовка фиксированных входных данных и наблюдаемых заглушек.
        var ownerId = Guid.NewGuid();
        var workspaces = new WorkspaceRepositoryStub();
        var unitOfWork = new UnitOfWorkStub();
        var handler = new CreateWorkspaceHandler(
            new CurrentUserStub(IsAuthenticated: true, ownerId),
            workspaces,
            unitOfWork,
            new ClockStub(_now));

        // Пробелы позволяют дополнительно проверить доменную нормализацию названия.
        var result = await handler.Handle(new CreateWorkspaceCommand(" Team "), CancellationToken.None);

        // Handler возвращает ID добавленного агрегата и сохраняет Unit of Work один раз.
        Assert.True(result.IsSuccess);
        var workspace = Assert.IsType<Workspace>(workspaces.AddedWorkspace);
        Assert.Equal(workspace.Id, result.Value);
        Assert.Equal("Team", workspace.Name);
        Assert.Equal(ownerId, workspace.CreatedByUserId);
        Assert.Equal(_now, workspace.CreatedAt);
        Assert.Equal(1, unitOfWork.SaveChangesCalls);

        // Доменный конструктор обязан добавить создателя как единственного владельца.
        var owner = Assert.Single(workspace.Members);
        Assert.Equal(ownerId, owner.UserId);
        Assert.Equal(WorkspaceRole.Owner, owner.Role);
    }

    // Имитирует данные пользователя, которые в API обычно извлекаются из JWT claims.
    private sealed record CurrentUserStub(bool IsAuthenticated, Guid UserId) : ICurrentUser;

    // Возвращает заранее заданное время вместо обращения к системным часам.
    private sealed record ClockStub(DateTime UtcNow) : IClock;

    // Запоминает агрегат, который handler передал на сохранение.
    private sealed class WorkspaceRepositoryStub : IWorkspaceRepository
    {
        public Workspace? AddedWorkspace { get; private set; }

        public Task AddAsync(Workspace workspace, CancellationToken ct)
        {
            AddedWorkspace = workspace;
            return Task.CompletedTask;
        }

        public Task<Workspace?> GetByIdAsync(Guid id, CancellationToken ct) =>
            throw new NotImplementedException();

        public Task<IReadOnlyList<Workspace>> GetForUserAsync(Guid userId, CancellationToken ct) =>
            throw new NotImplementedException();

        public void Remove(Workspace workspace) => throw new NotImplementedException();

        public Task<int> CountAsync(CancellationToken ct) => throw new NotImplementedException();
    }

    // Считает фиксации Unit of Work, не выполняя реальных операций с БД.
    private sealed class UnitOfWorkStub : IUnitOfWork
    {
        public int SaveChangesCalls { get; private set; }

        public Task SaveChangesAsync(CancellationToken ct)
        {
            SaveChangesCalls++;
            return Task.CompletedTask;
        }
    }
}
