using TaskApp.Domain.Workspaces;

namespace TaskApp.Application.Common;

/// <summary>
/// Централизует проверки участия в workspace и прав на задачи.
/// </summary>
public static class WorkspaceAccess
{
    /// <summary>
    /// Находит участие пользователя в workspace.
    /// </summary>
    /// <param name="workspace">Агрегат workspace.</param>
    /// <param name="userId">Идентификатор пользователя.</param>
    /// <returns>Участие или <see langword="null"/>, если пользователь не является участником.</returns>
    public static WorkspaceMember? Member(Workspace workspace, Guid userId) =>
        workspace.Members.SingleOrDefault(x => x.UserId == userId);

    /// <summary>
    /// Определяет, может ли участник управлять составом workspace.
    /// </summary>
    /// <param name="member">Участие действующего пользователя.</param>
    /// <returns><see langword="true"/> для администраторов и владельцев.</returns>
    public static bool CanManageMembers(WorkspaceMember member) =>
        member.Role is WorkspaceRole.Admin or WorkspaceRole.Owner;

    /// <summary>
    /// Определяет, может ли участник изменять задачу.
    /// </summary>
    /// <param name="member">Участие действующего пользователя.</param>
    /// <param name="userId">Идентификатор действующего пользователя.</param>
    /// <param name="item">Целевая задача.</param>
    /// <returns><see langword="true"/>, если доступ предоставлен ролью, авторством или назначением.</returns>
    public static bool CanManageTask(WorkspaceMember member, Guid userId, Domain.Tasks.TaskItem item) =>
        member.Role is WorkspaceRole.Admin or WorkspaceRole.Owner
        || item.CreatedByUserId == userId
        || item.AssigneeUserId == userId;
}
