using FluentValidation;
using MediatR;
using TaskApp.Application.Common;
using TaskApp.Domain.Tasks;
using TaskApp.Domain.Workspaces;

namespace TaskApp.Application.Comments;

/// <summary>Представляет комментарий к задаче, возвращаемый запросом.</summary>
/// <param name="Id">Идентификатор комментария.</param>
/// <param name="TaskId">Идентификатор комментируемой задачи.</param>
/// <param name="AuthorUserId">Идентификатор автора.</param>
/// <param name="Body">Текст комментария.</param>
/// <param name="CreatedAt">Время создания в UTC.</param>
public sealed record CommentDto(Guid Id, Guid TaskId, Guid AuthorUserId, string Body, DateTime CreatedAt);

/// <summary>Запрашивает все доступные комментарии к задаче workspace.</summary>
/// <param name="WorkspaceId">Идентификатор workspace.</param>
/// <param name="TaskId">Идентификатор задачи.</param>
public sealed record GetCommentsQuery(Guid WorkspaceId, Guid TaskId) : IRequest<Result<IReadOnlyList<CommentDto>>>;

/// <summary>Добавляет комментарий к задаче workspace.</summary>
/// <param name="WorkspaceId">Идентификатор workspace.</param>
/// <param name="TaskId">Идентификатор задачи.</param>
/// <param name="Body">Текст комментария.</param>
public sealed record AddCommentCommand(Guid WorkspaceId, Guid TaskId, string Body) : IRequest<Result<Guid>>;

/// <summary>Удаляет комментарий при наличии прав автора или подходящей роли.</summary>
/// <param name="WorkspaceId">Идентификатор workspace.</param>
/// <param name="TaskId">Идентификатор задачи.</param>
/// <param name="CommentId">Идентификатор комментария.</param>
public sealed record DeleteCommentCommand(Guid WorkspaceId, Guid TaskId, Guid CommentId) : IRequest<Result<bool>>;

/// <summary>Проверяет входные данные создания комментария.</summary>
public sealed class AddCommentValidator : AbstractValidator<AddCommentCommand>
{
    /// <summary>Инициализирует правила проверки комментария.</summary>
    public AddCommentValidator() => RuleFor(x => x.Body).NotEmpty().MaximumLength(TaskComment.MaxBodyLength);
}

/// <summary>Обрабатывает получение комментариев доступной задачи.</summary>
public sealed class GetCommentsHandler(
    ICurrentUser current,
    IWorkspaceRepository workspaces,
    ITaskRepository tasks,
    ICommentRepository comments)
    : IRequestHandler<GetCommentsQuery, Result<IReadOnlyList<CommentDto>>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<CommentDto>>> Handle(GetCommentsQuery query, CancellationToken ct)
    {
        var ws = await workspaces.GetByIdAsync(query.WorkspaceId, ct);
        if (ws is null || WorkspaceAccess.Member(ws, current.UserId) is null)
        {
            return Errors.NotFound<IReadOnlyList<CommentDto>>("Task");
        }

        var item = await tasks.GetByIdAsync(query.TaskId, ct);
        if (item is null || item.WorkspaceId != ws.Id)
        {
            return Errors.NotFound<IReadOnlyList<CommentDto>>("Task");
        }

        var list = await comments.GetForTaskAsync(item.Id, ct);
        var result = list
            .Select(comment => new CommentDto(
                comment.Id,
                comment.TaskId,
                comment.AuthorUserId,
                comment.Body,
                comment.CreatedAt))
            .ToArray();

        return Result<IReadOnlyList<CommentDto>>.Success(result);
    }
}

/// <summary>Обрабатывает создание комментария участником workspace.</summary>
public sealed class AddCommentHandler(
    ICurrentUser current,
    IWorkspaceRepository workspaces,
    ITaskRepository tasks,
    ICommentRepository comments,
    IUnitOfWork uow,
    IClock clock)
    : IRequestHandler<AddCommentCommand, Result<Guid>>
{
    /// <inheritdoc />
    public async Task<Result<Guid>> Handle(AddCommentCommand command, CancellationToken ct)
    {
        var ws = await workspaces.GetByIdAsync(command.WorkspaceId, ct);
        if (ws is null || WorkspaceAccess.Member(ws, current.UserId) is null)
        {
            return Errors.NotFound<Guid>("Task");
        }

        var item = await tasks.GetByIdAsync(command.TaskId, ct);
        if (item is null || item.WorkspaceId != ws.Id)
        {
            return Errors.NotFound<Guid>("Task");
        }

        var comment = TaskComment.Create(item.Id, current.UserId, command.Body, clock.UtcNow);
        await comments.AddAsync(comment, ct);
        await uow.SaveChangesAsync(ct);
        return Result<Guid>.Success(comment.Id);
    }
}

/// <summary>Обрабатывает удаление комментария с проверкой прав.</summary>
public sealed class DeleteCommentHandler(
    ICurrentUser current,
    IWorkspaceRepository workspaces,
    ITaskRepository tasks,
    ICommentRepository comments,
    IUnitOfWork uow)
    : IRequestHandler<DeleteCommentCommand, Result<bool>>
{
    /// <inheritdoc />
    public async Task<Result<bool>> Handle(DeleteCommentCommand command, CancellationToken ct)
    {
        var ws = await workspaces.GetByIdAsync(command.WorkspaceId, ct);
        if (ws is null)
        {
            return Errors.NotFound<bool>("Comment");
        }

        var actor = WorkspaceAccess.Member(ws, current.UserId);
        if (actor is null)
        {
            return Errors.NotFound<bool>("Comment");
        }

        var item = await tasks.GetByIdAsync(command.TaskId, ct);
        if (item is null || item.WorkspaceId != ws.Id)
        {
            return Errors.NotFound<bool>("Comment");
        }

        var comment = await comments.GetByIdAsync(command.CommentId, ct);
        if (comment is null || comment.TaskId != item.Id)
        {
            return Errors.NotFound<bool>("Comment");
        }

        if (comment.AuthorUserId != current.UserId && actor.Role is not (WorkspaceRole.Admin or WorkspaceRole.Owner))
        {
            return Errors.Forbidden<bool>();
        }

        comments.Remove(comment);
        await uow.SaveChangesAsync(ct);
        return Result<bool>.Success(true);
    }
}
