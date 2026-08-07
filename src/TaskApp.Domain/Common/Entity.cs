namespace TaskApp.Domain.Common;

/// <summary>
/// Определяет идентичность, общую для сохраняемых доменных сущностей.
/// </summary>
public abstract class Entity
{
    private readonly List<IDomainEvent> _domainEvents = [];

    /// <summary>
    /// Возвращает постоянный идентификатор сущности.
    /// </summary>
    public Guid Id { get; protected set; }

    /// <summary>Возвращает ещё не сохранённые доменные события агрегата.</summary>
    public IReadOnlyCollection<IDomainEvent> DomainEvents => _domainEvents;

    /// <summary>Добавляет событие, которое должно быть сохранено вместе с агрегатом.</summary>
    /// <param name="domainEvent">Доменное событие.</param>
    protected void Raise(IDomainEvent domainEvent) => _domainEvents.Add(domainEvent);

    /// <summary>Удаляет события после их переноса в Transactional Outbox.</summary>
    public void ClearDomainEvents() => _domainEvents.Clear();
}
