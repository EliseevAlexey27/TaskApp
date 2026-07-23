namespace TaskApp.Domain.Common;

/// <summary>
/// Представляет нарушение доменного инварианта TaskApp.
/// </summary>
/// <param name="message">Понятное человеку описание нарушенного правила.</param>
public sealed class DomainException(string message) : InvalidOperationException(message);
