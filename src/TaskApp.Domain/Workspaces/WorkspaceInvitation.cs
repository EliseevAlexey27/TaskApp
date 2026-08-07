using TaskApp.Domain.Common;
using TaskApp.Domain.Users;

namespace TaskApp.Domain.Workspaces;

/// <summary>
/// Определяет состояние приглашения в workspace.
/// </summary>
public enum InvitationStatus
{
    /// <summary>Приглашение можно принять.</summary>
    Pending,
    /// <summary>Приглашённый пользователь вступил в workspace.</summary>
    Accepted,
    /// <summary>Приглашение явно отозвано.</summary>
    Revoked
}

/// <summary>
/// Представляет ограниченное по времени приглашение вступить в workspace по email.
/// </summary>
public sealed class WorkspaceInvitation : Entity
{
    private WorkspaceInvitation()
    {
    }

    private WorkspaceInvitation(
        Guid workspaceId,
        Guid invitedBy,
        string email,
        string tokenHash,
        DateTime expiresAt,
        DateTime now)
    {
        Id = Guid.NewGuid();
        WorkspaceId = workspaceId;
        InvitedByUserId = invitedBy;
        Email = User.NormalizeEmail(email);
        TokenHash = tokenHash;
        ExpiresAt = expiresAt;
        CreatedAt = now;
        Raise(new WorkspaceInvitationCreatedDomainEvent(
            Guid.NewGuid(), Id, workspaceId, Email, expiresAt, now));
    }

    /// <summary>Возвращает идентификатор целевого workspace.</summary>
    public Guid WorkspaceId { get; private set; }

    /// <summary>Возвращает пользователя, отправившего приглашение.</summary>
    public Guid InvitedByUserId { get; private set; }

    /// <summary>Возвращает нормализованный email приглашённого пользователя.</summary>
    public string Email { get; private set; } = string.Empty;

    /// <summary>Возвращает хеш секретного токена принятия.</summary>
    public string TokenHash { get; private set; } = string.Empty;

    /// <summary>Возвращает текущий статус приглашения.</summary>
    public InvitationStatus Status { get; private set; } = InvitationStatus.Pending;

    /// <summary>Возвращает время истечения срока действия в UTC.</summary>
    public DateTime ExpiresAt { get; private set; }

    /// <summary>Возвращает время создания в UTC.</summary>
    public DateTime CreatedAt { get; private set; }

    /// <summary>
    /// Создаёт ожидающее принятия приглашение в workspace.
    /// </summary>
    /// <param name="workspaceId">Идентификатор целевого workspace.</param>
    /// <param name="invitedBy">Идентификатор приглашающего пользователя.</param>
    /// <param name="email">Email приглашённого пользователя.</param>
    /// <param name="tokenHash">Хеш секретного токена принятия.</param>
    /// <param name="expiresAt">Время истечения срока действия в UTC.</param>
    /// <param name="now">Текущее время в UTC.</param>
    /// <returns>Новое ожидающее приглашение.</returns>
    public static WorkspaceInvitation Create(
        Guid workspaceId,
        Guid invitedBy,
        string email,
        string tokenHash,
        DateTime expiresAt,
        DateTime now)
    {
        if (expiresAt <= now)
        {
            throw new ArgumentException("Срок действия приглашения должен быть в будущем.", nameof(expiresAt));
        }

        return new(workspaceId, invitedBy, email, tokenHash, expiresAt, now);
    }

    /// <summary>
    /// Принимает приглашение пользователем с совпадающим email.
    /// </summary>
    /// <param name="normalizedUserEmail">Нормализованный email принимающего пользователя.</param>
    /// <param name="now">Текущее время в UTC.</param>
    /// <exception cref="DomainException">Возникает, если приглашение недоступно, просрочено или предназначено другому email.</exception>
    public void Accept(string normalizedUserEmail, DateTime now)
    {
        if (Status != InvitationStatus.Pending)
        {
            throw new DomainException("Приглашение больше не ожидает принятия.");
        }

        if (ExpiresAt <= now)
        {
            throw new DomainException("Срок действия приглашения истёк.");
        }

        if (Email != User.NormalizeEmail(normalizedUserEmail))
        {
            throw new DomainException("Приглашение предназначено для другого email.");
        }

        Status = InvitationStatus.Accepted;
    }
}
