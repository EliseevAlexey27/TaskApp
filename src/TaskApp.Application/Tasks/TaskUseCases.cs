using FluentValidation;
using MediatR;
using TaskApp.Application.Common;
using TaskApp.Domain.Tasks;

namespace TaskApp.Application.Tasks;

/// <summary>Представляет данные задачи, возвращаемые клиентам API.</summary>
/// <param name="Id">Идентификатор задачи.</param>
/// <param name="WorkspaceId">Идентификатор workspace-владельца.</param>
/// <param name="CreatedByUserId">Идентификатор создателя.</param>
/// <param name="AssigneeUserId">Необязательный идентификатор исполнителя.</param>
/// <param name="Title">Название задачи.</param>
/// <param name="Description">Необязательное описание.</param>
/// <param name="Status">Состояние жизненного цикла.</param>
/// <param name="Priority">Бизнес-приоритет.</param>
/// <param name="DueAt">Необязательный срок выполнения в UTC.</param>
/// <param name="CreatedAt">Время создания в UTC.</param>
/// <param name="UpdatedAt">Время последнего изменения в UTC.</param>
public sealed record TaskDto(Guid Id, Guid WorkspaceId, Guid CreatedByUserId, Guid? AssigneeUserId, string Title,
    string? Description, TaskItemStatus Status, TaskPriority Priority, DateTime? DueAt, DateTime CreatedAt, DateTime UpdatedAt);

/// <summary>Создаёт задачу внутри workspace.</summary>
/// <param name="WorkspaceId">Идентификатор workspace.</param>
/// <param name="Title">Название задачи.</param>
/// <param name="Description">Необязательное описание.</param>
/// <param name="Priority">Начальный приоритет.</param>
/// <param name="DueAt">Необязательный срок выполнения в UTC.</param>
/// <param name="AssigneeId">Необязательный идентификатор исполнителя.</param>
public sealed record CreateTaskCommand(
    Guid WorkspaceId,
    string Title,
    string? Description,
    TaskPriority Priority,
    DateTime? DueAt,
    Guid? AssigneeId)
    : IRequest<Result<Guid>>;

/// <summary>Запрашивает одну задачу в workspace.</summary>
/// <param name="WorkspaceId">Идентификатор workspace.</param>
/// <param name="TaskId">Идентификатор задачи.</param>
public sealed record GetTaskQuery(Guid WorkspaceId, Guid TaskId) : IRequest<Result<TaskDto>>;

/// <summary>Ищет задачи в workspace.</summary>
/// <param name="WorkspaceId">Идентификатор workspace.</param>
/// <param name="Search">Критерии пагинации, фильтрации и сортировки.</param>
public sealed record SearchTasksQuery(Guid WorkspaceId, TaskSearch Search) : IRequest<Result<PagedResult<TaskDto>>>;

/// <summary>Обновляет изменяемые данные и состояние жизненного цикла задачи.</summary>
/// <param name="WorkspaceId">Идентификатор workspace.</param>
/// <param name="TaskId">Идентификатор задачи.</param>
/// <param name="Title">Новое название.</param>
/// <param name="Description">Новое необязательное описание.</param>
/// <param name="Priority">Новый приоритет.</param>
/// <param name="DueAt">Новый необязательный срок выполнения в UTC.</param>
/// <param name="AssigneeId">Новый необязательный идентификатор исполнителя.</param>
/// <param name="Status">Запрашиваемое состояние жизненного цикла.</param>
public sealed record UpdateTaskCommand(Guid WorkspaceId, Guid TaskId, string Title, string? Description, TaskPriority Priority,
    DateTime? DueAt, Guid? AssigneeId, TaskItemStatus Status) : IRequest<Result<bool>>;

/// <summary>Удаляет задачу из workspace.</summary>
/// <param name="WorkspaceId">Идентификатор workspace.</param>
/// <param name="TaskId">Идентификатор задачи.</param>
public sealed record DeleteTaskCommand(Guid WorkspaceId, Guid TaskId) : IRequest<Result<bool>>;

/// <summary>Проверяет входные данные создания задачи.</summary>
public sealed class CreateTaskValidator : AbstractValidator<CreateTaskCommand>
{
    /// <summary>Инициализирует правила проверки создания задачи.</summary>
    public CreateTaskValidator()
    {
        RuleFor(x => x.Title).NotEmpty().MaximumLength(TaskItem.MaxTitleLength);
        RuleFor(x => x.Description).MaximumLength(TaskItem.MaxDescriptionLength);
    }
}

/// <summary>Проверяет пагинацию, текст и сортировку поиска задач.</summary>
public sealed class SearchTasksValidator : AbstractValidator<SearchTasksQuery>
{
    private static readonly string[] _sorts =
        ["created-desc", "created-asc", "due-asc", "due-desc", "title-asc", "title-desc"];

    /// <summary>Инициализирует правила проверки поиска задач.</summary>
    public SearchTasksValidator()
    {
        RuleFor(x => x.Search.Page).GreaterThan(0);
        RuleFor(x => x.Search.PageSize).InclusiveBetween(1, 100);
        RuleFor(x => x.Search.Search).MaximumLength(200);
        RuleFor(x => x.Search.Sort).Must(_sorts.Contains).WithMessage("Unsupported sort value.");
    }
}

internal static class TaskMappings
{
    public static TaskDto ToDto(this TaskItem x) => new(x.Id, x.WorkspaceId, x.CreatedByUserId, x.AssigneeUserId,
        x.Title, x.Description, x.Status, x.Priority, x.DueAt, x.CreatedAt, x.UpdatedAt);
}

/// <summary>Обрабатывает создание задачи с проверкой прав.</summary>
public sealed class CreateTaskHandler(
    ICurrentUser current,
    IWorkspaceRepository workspaces,
    ITaskRepository tasks,
    IUnitOfWork uow,
    IClock clock,
    ITaskReadCache cache)
    : IRequestHandler<CreateTaskCommand, Result<Guid>>
{
    /// <inheritdoc />
    public async Task<Result<Guid>> Handle(CreateTaskCommand command, CancellationToken ct)
    {
        var ws = await workspaces.GetByIdAsync(command.WorkspaceId, ct);
        if (ws is null)
        {
            return Errors.NotFound<Guid>("Workspace");
        }

        if (WorkspaceAccess.Member(ws, current.UserId) is null)
        {
            return Errors.NotFound<Guid>("Workspace");
        }

        if (command.AssigneeId is { } assignee && WorkspaceAccess.Member(ws, assignee) is null)
        {
            return Result<Guid>.Failure(
                ErrorType.Validation,
                "task.invalid_assignee",
                "Assignee must be a member of the workspace.");
        }

        var item = TaskItem.Create(
            ws.Id,
            current.UserId,
            command.Title,
            command.Description,
            command.Priority,
            command.DueAt,
            clock.UtcNow);
        if (command.AssigneeId is not null)
        {
            item.Assign(command.AssigneeId, clock.UtcNow);
        }

        await tasks.AddAsync(item, ct);
        await uow.SaveChangesAsync(ct);
        await cache.InvalidateWorkspaceAsync(ws.Id, ct);
        return Result<Guid>.Success(item.Id);
    }
}

/// <summary>Обрабатывает получение одной задачи в границах tenant.</summary>
public sealed class GetTaskHandler(ICurrentUser current, IWorkspaceRepository workspaces, ITaskRepository tasks, ITaskReadCache cache)
    : IRequestHandler<GetTaskQuery, Result<TaskDto>>
{
    /// <inheritdoc />
    public async Task<Result<TaskDto>> Handle(GetTaskQuery query, CancellationToken ct)
    {
        var ws = await workspaces.GetByIdAsync(query.WorkspaceId, ct);
        if (ws is null || WorkspaceAccess.Member(ws, current.UserId) is null)
        {
            return Errors.NotFound<TaskDto>("Task");
        }

        var cached = await cache.GetTaskAsync(ws.Id, query.TaskId, ct);
        if (cached is not null)
        {
            return Result<TaskDto>.Success(cached);
        }

        var item = await tasks.GetByIdAsync(query.TaskId, ct);
        if (item is null || item.WorkspaceId != ws.Id)
        {
            return Errors.NotFound<TaskDto>("Task");
        }

        var dto = item.ToDto();
        await cache.SetTaskAsync(ws.Id, dto, ct);
        return Result<TaskDto>.Success(dto);
    }
}

/// <summary>Обрабатывает постраничный и фильтруемый поиск задач для участника workspace.</summary>
public sealed class SearchTasksHandler(ICurrentUser current, IWorkspaceRepository workspaces, ITaskRepository tasks, ITaskReadCache cache)
    : IRequestHandler<SearchTasksQuery, Result<PagedResult<TaskDto>>>
{
    /// <inheritdoc />
    public async Task<Result<PagedResult<TaskDto>>> Handle(SearchTasksQuery query, CancellationToken ct)
    {
        var ws = await workspaces.GetByIdAsync(query.WorkspaceId, ct);
        if (ws is null || WorkspaceAccess.Member(ws, current.UserId) is null)
        {
            return Errors.NotFound<PagedResult<TaskDto>>("Workspace");
        }

        var cached = await cache.GetSearchAsync(ws.Id, query.Search, ct);
        if (cached is not null)
        {
            return Result<PagedResult<TaskDto>>.Success(cached);
        }

        var page = await tasks.SearchAsync(ws.Id, query.Search, ct);
        var result = new PagedResult<TaskDto>(
            page.Items.Select(task => task.ToDto()).ToArray(),
            page.Page,
            page.PageSize,
            page.TotalCount);

        await cache.SetSearchAsync(ws.Id, query.Search, result, ct);
        return Result<PagedResult<TaskDto>>.Success(result);
    }
}

/// <summary>Обрабатывает изменение задачи с проверкой прав.</summary>
public sealed class UpdateTaskHandler(
    ICurrentUser current,
    IWorkspaceRepository workspaces,
    ITaskRepository tasks,
    IUnitOfWork uow,
    IClock clock,
    ITaskReadCache cache)
    : IRequestHandler<UpdateTaskCommand, Result<bool>>
{
    /// <inheritdoc />
    public async Task<Result<bool>> Handle(UpdateTaskCommand command, CancellationToken ct)
    {
        var ws = await workspaces.GetByIdAsync(command.WorkspaceId, ct);
        if (ws is null)
        {
            return Errors.NotFound<bool>("Task");
        }

        var actor = WorkspaceAccess.Member(ws, current.UserId);
        if (actor is null)
        {
            return Errors.NotFound<bool>("Task");
        }

        var item = await tasks.GetByIdAsync(command.TaskId, ct);
        if (item is null || item.WorkspaceId != ws.Id)
        {
            return Errors.NotFound<bool>("Task");
        }

        if (!WorkspaceAccess.CanManageTask(actor, current.UserId, item))
        {
            return Errors.Forbidden<bool>();
        }

        if (command.AssigneeId is { } assignee && WorkspaceAccess.Member(ws, assignee) is null)
        {
            return Result<bool>.Failure(
                ErrorType.Validation,
                "task.invalid_assignee",
                "Assignee must be a member of the workspace.");
        }

        item.Update(command.Title, command.Description, command.Priority, command.DueAt, clock.UtcNow);
        item.Assign(command.AssigneeId, clock.UtcNow);
        item.ChangeStatus(command.Status, clock.UtcNow);
        await uow.SaveChangesAsync(ct);
        await cache.InvalidateWorkspaceAsync(ws.Id, ct);
        return Result<bool>.Success(true);
    }
}

/// <summary>Обрабатывает удаление задачи администратором или владельцем.</summary>
public sealed class DeleteTaskHandler(
    ICurrentUser current,
    IWorkspaceRepository workspaces,
    ITaskRepository tasks,
    IUnitOfWork uow,
    ITaskReadCache cache)
    : IRequestHandler<DeleteTaskCommand, Result<bool>>
{
    /// <inheritdoc />
    public async Task<Result<bool>> Handle(DeleteTaskCommand command, CancellationToken ct)
    {
        var ws = await workspaces.GetByIdAsync(command.WorkspaceId, ct);
        if (ws is null)
        {
            return Errors.NotFound<bool>("Task");
        }

        var actor = WorkspaceAccess.Member(ws, current.UserId);
        if (actor is null)
        {
            return Errors.NotFound<bool>("Task");
        }

        var item = await tasks.GetByIdAsync(command.TaskId, ct);
        if (item is null || item.WorkspaceId != ws.Id)
        {
            return Errors.NotFound<bool>("Task");
        }

        if (actor.Role is not (Domain.Workspaces.WorkspaceRole.Admin or Domain.Workspaces.WorkspaceRole.Owner))
        {
            return Errors.Forbidden<bool>();
        }

        tasks.Remove(item);
        await uow.SaveChangesAsync(ct);
        await cache.InvalidateWorkspaceAsync(ws.Id, ct);
        return Result<bool>.Success(true);
    }
}
