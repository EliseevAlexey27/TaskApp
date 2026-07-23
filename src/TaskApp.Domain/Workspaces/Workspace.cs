using TaskApp.Domain.Common;

namespace TaskApp.Domain.Workspaces;

/// <summary>
/// Представляет границу совместной работы, объединяющую участников, задачи и приглашения.
/// </summary>
public sealed class Workspace : Entity
{
    /// <summary>Максимально допустимая длина названия workspace.</summary>
    public const int MaxNameLength = 120;

    private readonly List<WorkspaceMember> _members = [];
    private Workspace() { }
    private Workspace(string name, Guid ownerId, DateTime now)
    {
        Id = Guid.NewGuid();
        Name = ValidateName(name);
        CreatedByUserId = ownerId;
        CreatedAt = UpdatedAt = now;
        _members.Add(new WorkspaceMember(Id, ownerId, WorkspaceRole.Owner, now));
    }

    /// <summary>Возвращает название workspace.</summary>
    public string Name { get; private set; } = string.Empty;

    /// <summary>Возвращает пользователя, который создал workspace.</summary>
    public Guid CreatedByUserId { get; private set; }

    /// <summary>Возвращает время создания в UTC.</summary>
    public DateTime CreatedAt { get; private set; }

    /// <summary>Возвращает время последнего изменения workspace или состава участников в UTC.</summary>
    public DateTime UpdatedAt { get; private set; }

    /// <summary>Возвращает текущих участников workspace.</summary>
    public IReadOnlyCollection<WorkspaceMember> Members => _members;

    /// <summary>
    /// Создаёт workspace и добавляет создателя в роли владельца.
    /// </summary>
    /// <param name="name">Название workspace.</param>
    /// <param name="ownerId">Идентификатор создающего владельца.</param>
    /// <param name="now">Текущее время в UTC.</param>
    /// <returns>Новый агрегат workspace.</returns>
    public static Workspace Create(string name, Guid ownerId, DateTime now) => new(name, ownerId, now);

    /// <summary>
    /// Добавляет пользователя в workspace с указанной ролью.
    /// </summary>
    /// <param name="userId">Идентификатор пользователя.</param>
    /// <param name="role">Начальная роль в workspace.</param>
    /// <param name="now">Текущее время в UTC.</param>
    /// <exception cref="DomainException">Возникает при повторном добавлении участника или второго владельца.</exception>
    public void AddMember(Guid userId, WorkspaceRole role, DateTime now)
    {
        if (_members.Any(x => x.UserId == userId))
        {
            throw new DomainException("Пользователь уже является участником workspace.");
        }

        if (role == WorkspaceRole.Owner && _members.Any(x => x.Role == WorkspaceRole.Owner))
        {
            throw new DomainException("У workspace уже есть владелец.");
        }

        _members.Add(new WorkspaceMember(Id, userId, role, now));
        UpdatedAt = now;
    }

    /// <summary>
    /// Изменяет роль существующего участника без передачи владения.
    /// </summary>
    /// <param name="userId">Идентификатор участника.</param>
    /// <param name="role">Запрашиваемая роль.</param>
    /// <param name="now">Текущее время в UTC.</param>
    /// <exception cref="DomainException">Возникает, если участник не найден или операция изменяет владельца.</exception>
    public void ChangeMemberRole(Guid userId, WorkspaceRole role, DateTime now)
    {
        var member = _members.SingleOrDefault(x => x.UserId == userId)
            ?? throw new DomainException("Участник не найден.");

        if (member.Role == WorkspaceRole.Owner && role != WorkspaceRole.Owner)
        {
            throw new DomainException("Перед изменением роли владельца передайте право владения workspace.");
        }

        if (role == WorkspaceRole.Owner && member.Role != WorkspaceRole.Owner)
        {
            throw new DomainException("Чтобы назначить роль владельца, используйте передачу права владения workspace.");
        }

        member.ChangeRole(role);
        UpdatedAt = now;
    }

    /// <summary>
    /// Удаляет из workspace участника, не являющегося владельцем.
    /// </summary>
    /// <param name="userId">Идентификатор участника.</param>
    /// <param name="now">Текущее время в UTC.</param>
    /// <exception cref="DomainException">Возникает, если участник не найден или является владельцем.</exception>
    public void RemoveMember(Guid userId, DateTime now)
    {
        var member = _members.SingleOrDefault(x => x.UserId == userId) ?? throw new DomainException("Участник не найден.");
        if (member.Role == WorkspaceRole.Owner)
        {
            throw new DomainException("Владельца workspace нельзя удалить.");
        }

        _members.Remove(member);
        UpdatedAt = now;
    }

    private static string ValidateName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new ArgumentException("Название workspace обязательно.", nameof(name));
        }

        name = name.Trim();
        if (name.Length > MaxNameLength)
        {
            throw new ArgumentException(
                $"Название workspace не может превышать {MaxNameLength} символов.",
                nameof(name));
        }

        return name;
    }
}
