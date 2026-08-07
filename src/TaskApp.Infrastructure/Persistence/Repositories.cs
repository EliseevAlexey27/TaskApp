using Microsoft.EntityFrameworkCore;
using TaskApp.Application.Common;
using TaskApp.Domain.Tasks;
using TaskApp.Domain.Users;
using TaskApp.Domain.Workspaces;

namespace TaskApp.Infrastructure.Persistence;

public sealed class UserRepository(AppDbContext db) : IUserRepository
{
    public Task<User?> GetByIdAsync(Guid id, CancellationToken ct) =>
        db.Users.SingleOrDefaultAsync(user => user.Id == id, ct);

    public Task<User?> GetByEmailAsync(string normalizedEmail, CancellationToken ct) =>
        db.Users.SingleOrDefaultAsync(user => user.Email == normalizedEmail, ct);

    public async Task AddAsync(User user, CancellationToken ct) =>
        await db.Users.AddAsync(user, ct);

    public Task<int> CountAsync(CancellationToken ct) => db.Users.CountAsync(ct);
}

public sealed class WorkspaceRepository(AppDbContext db) : IWorkspaceRepository
{
    public Task<Workspace?> GetByIdAsync(Guid id, CancellationToken ct) =>
        db.Workspaces
            .Include(workspace => workspace.Members)
            .SingleOrDefaultAsync(workspace => workspace.Id == id, ct);

    public async Task<IReadOnlyList<Workspace>> GetForUserAsync(Guid userId, CancellationToken ct) =>
        await db.Workspaces
            .Include(workspace => workspace.Members)
            .Where(workspace => workspace.Members.Any(member => member.UserId == userId))
            .OrderBy(workspace => workspace.Name)
            .ToListAsync(ct);

    public async Task AddAsync(Workspace workspace, CancellationToken ct) =>
        await db.Workspaces.AddAsync(workspace, ct);

    public void Remove(Workspace workspace) => db.Workspaces.Remove(workspace);

    public Task<int> CountAsync(CancellationToken ct) => db.Workspaces.CountAsync(ct);
}

public sealed class InvitationRepository(AppDbContext db) : IInvitationRepository
{
    public Task<bool> HasPendingAsync(
        Guid workspaceId,
        string normalizedEmail,
        DateTime now,
        CancellationToken ct) =>
        db.Invitations.AnyAsync(
            invitation => invitation.WorkspaceId == workspaceId
                && invitation.Email == normalizedEmail
                && invitation.Status == InvitationStatus.Pending
                && invitation.ExpiresAt > now,
            ct);

    public Task<WorkspaceInvitation?> GetByTokenHashAsync(string hash, CancellationToken ct) =>
        db.Invitations.SingleOrDefaultAsync(invitation => invitation.TokenHash == hash, ct);

    public async Task AddAsync(WorkspaceInvitation invitation, CancellationToken ct) =>
        await db.Invitations.AddAsync(invitation, ct);
}

public sealed class TaskRepository(AppDbContext db) : ITaskRepository
{
    public Task<TaskItem?> GetByIdAsync(Guid id, CancellationToken ct) =>
        db.Tasks.SingleOrDefaultAsync(task => task.Id == id, ct);

    public async Task<PagedResult<TaskItem>> SearchAsync(
        Guid workspaceId,
        TaskSearch search,
        CancellationToken ct)
    {
        var query = db.Tasks
            .AsNoTracking()
            .Where(task => task.WorkspaceId == workspaceId);

        if (!string.IsNullOrWhiteSpace(search.Search))
        {
            var pattern = $"%{search.Search.Trim()}%";
            query = query.Where(task =>
                EF.Functions.ILike(task.Title, pattern)
                || task.Description != null && EF.Functions.ILike(task.Description, pattern));
        }

        if (search.Status is not null)
        {
            query = query.Where(task => task.Status == search.Status);
        }

        if (search.Priority is not null)
        {
            query = query.Where(task => task.Priority == search.Priority);
        }

        if (search.AssigneeId is not null)
        {
            query = query.Where(task => task.AssigneeUserId == search.AssigneeId);
        }

        if (search.DueFrom is not null)
        {
            query = query.Where(task => task.DueAt >= search.DueFrom);
        }

        if (search.DueTo is not null)
        {
            query = query.Where(task => task.DueAt <= search.DueTo);
        }

        var totalCount = await query.CountAsync(ct);
        query = ApplySort(query, search.Sort);

        var items = await query
            .Skip((search.Page - 1) * search.PageSize)
            .Take(search.PageSize)
            .ToListAsync(ct);

        return new PagedResult<TaskItem>(items, search.Page, search.PageSize, totalCount);
    }

    public async Task AddAsync(TaskItem item, CancellationToken ct) =>
        await db.Tasks.AddAsync(item, ct);

    public void Remove(TaskItem item) => db.Tasks.Remove(item);

    public Task<int> CountAsync(CancellationToken ct) => db.Tasks.CountAsync(ct);

    public async Task<IReadOnlyList<TaskItem>> GetDeadlinesAsync(DateTime from, DateTime until, CancellationToken ct) =>
        await db.Tasks
            .Where(task => task.AssigneeUserId != null
                && task.DueAt >= from
                && task.DueAt <= until
                && task.Status != TaskItemStatus.Done
                && task.Status != TaskItemStatus.Cancelled)
            .OrderBy(task => task.DueAt)
            .ToListAsync(ct);

    private static IQueryable<TaskItem> ApplySort(IQueryable<TaskItem> query, string sort) =>
        sort switch
        {
            "created-asc" => query.OrderBy(task => task.CreatedAt),
            "due-asc" => query.OrderBy(task => task.DueAt),
            "due-desc" => query.OrderByDescending(task => task.DueAt),
            "title-asc" => query.OrderBy(task => task.Title),
            "title-desc" => query.OrderByDescending(task => task.Title),
            _ => query.OrderByDescending(task => task.CreatedAt)
        };
}

public sealed class CommentRepository(AppDbContext db) : ICommentRepository
{
    public Task<TaskComment?> GetByIdAsync(Guid id, CancellationToken ct) =>
        db.Comments.SingleOrDefaultAsync(comment => comment.Id == id, ct);

    public async Task<IReadOnlyList<TaskComment>> GetForTaskAsync(Guid taskId, CancellationToken ct) =>
        await db.Comments
            .AsNoTracking()
            .Where(comment => comment.TaskId == taskId)
            .OrderBy(comment => comment.CreatedAt)
            .ToListAsync(ct);

    public async Task AddAsync(TaskComment comment, CancellationToken ct) =>
        await db.Comments.AddAsync(comment, ct);

    public void Remove(TaskComment comment) => db.Comments.Remove(comment);
}

public sealed class RefreshTokenRepository(AppDbContext db) : IRefreshTokenRepository
{
    public Task<RefreshToken?> GetByHashAsync(string hash, CancellationToken ct) =>
        db.RefreshTokens.SingleOrDefaultAsync(token => token.TokenHash == hash, ct);

    public async Task AddAsync(RefreshToken token, CancellationToken ct) =>
        await db.RefreshTokens.AddAsync(token, ct);
}
