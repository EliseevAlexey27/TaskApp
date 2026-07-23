namespace TaskApp.Domain.Workspaces;

/// <summary>
/// Представляет участие пользователя в workspace с назначенной ролью.
/// </summary>
public sealed class WorkspaceMember
{
    private WorkspaceMember()
    {
    }

    internal WorkspaceMember(Guid workspaceId, Guid userId, WorkspaceRole role, DateTime joinedAt) =>
        (WorkspaceId, UserId, Role, JoinedAt) = (workspaceId, userId, role, joinedAt);

    /// <summary>Возвращает идентификатор workspace.</summary>
    public Guid WorkspaceId { get; private set; }

    /// <summary>Возвращает идентификатор пользователя-участника.</summary>
    public Guid UserId { get; private set; }

    /// <summary>Возвращает роль с правами внутри workspace.</summary>
    public WorkspaceRole Role { get; private set; }

    /// <summary>Возвращает время вступления в workspace в UTC.</summary>
    public DateTime JoinedAt { get; private set; }

    internal void ChangeRole(WorkspaceRole role) => Role = role;
}
