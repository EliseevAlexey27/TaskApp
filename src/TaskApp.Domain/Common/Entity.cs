namespace TaskApp.Domain.Common;

/// <summary>
/// Определяет идентичность, общую для сохраняемых доменных сущностей.
/// </summary>
public abstract class Entity
{
    /// <summary>
    /// Возвращает постоянный идентификатор сущности.
    /// </summary>
    public Guid Id { get; protected set; }
}
