using TaskApp.Domain.Common;

namespace TaskApp.Domain.Users;

/// <summary>
/// Представляет зарегистрированного пользователя TaskApp и состояние его учётной записи.
/// </summary>
public sealed class User : Entity
{
    private User()
    {
    }

    private User(string email, string displayName, string passwordHash)
    {
        Id = Guid.NewGuid();
        Email = NormalizeEmail(email);
        DisplayName = Required(displayName, 100, nameof(displayName));
        PasswordHash = passwordHash;
        CreatedAt = DateTime.UtcNow;
    }

    /// <summary>Возвращает нормализованный email без учёта регистра.</summary>
    public string Email { get; private set; } = string.Empty;

    /// <summary>Возвращает имя, отображаемое другим пользователям.</summary>
    public string DisplayName { get; private set; } = string.Empty;

    /// <summary>Возвращает безопасный хеш пароля; исходный пароль никогда не сохраняется.</summary>
    public string PasswordHash { get; private set; } = string.Empty;

    /// <summary>Возвращает признак доступа пользователя к глобальному административному API.</summary>
    public bool IsSystemAdmin { get; private set; }

    /// <summary>Возвращает признак возможности аутентификации учётной записи.</summary>
    public bool IsActive { get; private set; } = true;

    /// <summary>Возвращает время создания учётной записи в UTC.</summary>
    public DateTime CreatedAt { get; private set; }

    /// <summary>
    /// Создаёт активную учётную запись пользователя.
    /// </summary>
    /// <param name="email">Email пользователя.</param>
    /// <param name="displayName">Публичное отображаемое имя.</param>
    /// <param name="passwordHash">Предварительно вычисленный хеш пароля.</param>
    /// <returns>Новый агрегат пользователя.</returns>
    public static User Create(string email, string displayName, string passwordHash) =>
        new(email, displayName, passwordHash);

    /// <summary>
    /// Нормализует email для поиска пользователя без учёта регистра.
    /// </summary>
    /// <param name="email">Email, который требуется нормализовать.</param>
    /// <returns>Строка без окружающих пробелов, приведённая к верхнему регистру.</returns>
    public static string NormalizeEmail(string email)
    {
        if (string.IsNullOrWhiteSpace(email) || !email.Contains('@'))
        {
            throw new ArgumentException("Необходимо указать корректный email.", nameof(email));
        }

        return email.Trim().ToUpperInvariant();
    }

    private static string Required(string value, int max, string name)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            throw new ArgumentException($"Параметр {name} обязателен.", name);
        }

        value = value.Trim();
        if (value.Length > max)
        {
            throw new ArgumentException($"Параметр {name} не может превышать {max} символов.", name);
        }

        return value;
    }
}
