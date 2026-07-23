namespace TaskApp.Domain.Workspaces;

/// <summary>
/// Определяет права, предоставленные пользователю внутри workspace.
/// </summary>
public enum WorkspaceRole
{
    /// <summary>
    /// Может просматривать данные workspace и работать с разрешёнными задачами и комментариями.
    /// </summary>
    Member,

    /// <summary>
    /// Может управлять участниками и всеми задачами, кроме операций, доступных только владельцу.
    /// </summary>
    Admin,

    /// <summary>
    /// Полностью управляет workspace и его жизненным циклом.
    /// </summary>
    Owner
}
