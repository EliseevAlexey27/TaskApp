using TaskApp.Domain.Common;

namespace TaskApp.Domain.Users;

/// <summary>
/// Представляет сохранённый хеш refresh token, который можно ротировать или отозвать.
/// </summary>
public sealed class RefreshToken : Entity
{
    private RefreshToken()
    {
    }

    private RefreshToken(Guid userId, string tokenHash, DateTime expiresAt, DateTime now)
    {
        Id = Guid.NewGuid();
        UserId = userId;
        TokenHash = tokenHash;
        ExpiresAt = expiresAt;
        CreatedAt = now;
    }

    /// <summary>Возвращает идентификатор пользователя-владельца.</summary>
    public Guid UserId { get; private set; }

    /// <summary>Возвращает SHA-256-хеш секретного значения токена.</summary>
    public string TokenHash { get; private set; } = string.Empty;

    /// <summary>Возвращает время истечения срока действия в UTC.</summary>
    public DateTime ExpiresAt { get; private set; }

    /// <summary>Возвращает время создания в UTC.</summary>
    public DateTime CreatedAt { get; private set; }

    /// <summary>Возвращает время отзыва в UTC, если токен отозван.</summary>
    public DateTime? RevokedAt { get; private set; }

    /// <summary>Возвращает идентификатор заменившего токена, созданного при ротации.</summary>
    public Guid? ReplacedByTokenId { get; private set; }

    /// <summary>
    /// Определяет, можно ли использовать токен в указанное время.
    /// </summary>
    /// <param name="now">Текущее время в UTC.</param>
    /// <returns><see langword="true"/>, если токен не отозван и не просрочен.</returns>
    public bool IsActive(DateTime now) => RevokedAt is null && ExpiresAt > now;

    /// <summary>
    /// Создаёт сохраняемую запись refresh token по его хешу.
    /// </summary>
    /// <param name="userId">Идентификатор пользователя-владельца.</param>
    /// <param name="hash">Хеш секретного значения токена.</param>
    /// <param name="expiresAt">Время истечения срока действия в UTC.</param>
    /// <param name="now">Текущее время в UTC.</param>
    /// <returns>Новая запись refresh token.</returns>
    public static RefreshToken Create(Guid userId, string hash, DateTime expiresAt, DateTime now) =>
        new(userId, hash, expiresAt, now);

    /// <summary>
    /// Отзывает токен и при необходимости связывает его с заменой, созданной при ротации.
    /// </summary>
    /// <param name="now">Текущее время в UTC.</param>
    /// <param name="replacementId">Идентификатор заменившего токена, если он создан при ротации.</param>
    /// <exception cref="DomainException">Возникает, если токен уже был отозван.</exception>
    public void Revoke(DateTime now, Guid? replacementId = null)
    {
        if (RevokedAt is not null)
        {
            throw new DomainException("Refresh token уже отозван.");
        }

        RevokedAt = now;
        ReplacedByTokenId = replacementId;
    }
}
