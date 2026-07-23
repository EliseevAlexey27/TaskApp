namespace TaskApp.Application.Common;

/// <summary>
/// Классифицирует ошибку Application для преобразования в статус транспортного слоя.
/// </summary>
public enum ErrorType
{
    /// <summary>Данные запроса или бизнес-ввод некорректны.</summary>
    Validation,
    /// <summary>Для операции требуется аутентифицированный пользователь.</summary>
    Unauthorized,
    /// <summary>У аутентифицированного пользователя недостаточно прав.</summary>
    Forbidden,
    /// <summary>Запрошенный ресурс недоступен или не существует.</summary>
    NotFound,
    /// <summary>Запрос конфликтует с существующим состоянием.</summary>
    Conflict
}

/// <summary>
/// Описывает стабильную ошибку Application, возвращаемую use case.
/// </summary>
/// <param name="Type">Категория ошибки для транспортного слоя.</param>
/// <param name="Code">Стабильный машиночитаемый код ошибки.</param>
/// <param name="Message">Понятное человеку описание ошибки.</param>
public sealed record AppError(ErrorType Type, string Code, string Message);

/// <summary>
/// Представляет успешное значение либо ошибку Application.
/// </summary>
/// <typeparam name="T">Тип успешного значения.</typeparam>
/// <param name="Value">Успешное значение, если оно присутствует.</param>
/// <param name="Error">Ошибка Application, если она присутствует.</param>
public readonly record struct Result<T>(T? Value, AppError? Error)
{
    /// <summary>Возвращает признак успешного выполнения операции.</summary>
    public bool IsSuccess => Error is null;

    /// <summary>Создаёт успешный результат.</summary>
    /// <param name="value">Успешное значение.</param>
    /// <returns>Успешный результат.</returns>
    public static Result<T> Success(T value) => new(value, null);

    /// <summary>Создаёт неуспешный результат.</summary>
    /// <param name="type">Категория ошибки.</param>
    /// <param name="code">Стабильный код ошибки.</param>
    /// <param name="message">Понятное человеку описание.</param>
    /// <returns>Неуспешный результат.</returns>
    public static Result<T> Failure(ErrorType type, string code, string message) =>
        new(default, new AppError(type, code, message));
}

/// <summary>
/// Создаёт распространённые ошибки Application со стабильными кодами.
/// </summary>
public static class Errors
{
    /// <summary>Создаёт результат, требующий аутентификации.</summary>
    /// <typeparam name="T">Ожидаемый тип успешного значения.</typeparam>
    /// <returns>Результат с ошибкой аутентификации.</returns>
    public static Result<T> Unauthorized<T>() =>
        Result<T>.Failure(
            ErrorType.Unauthorized,
            "auth.unauthorized",
            "Authentication is required.");

    /// <summary>Создаёт результат для ненайденного ресурса.</summary>
    /// <typeparam name="T">Ожидаемый тип успешного значения.</typeparam>
    /// <param name="resource">Отображаемое название ресурса.</param>
    /// <returns>Результат с ошибкой отсутствия ресурса.</returns>
    public static Result<T> NotFound<T>(string resource) =>
        Result<T>.Failure(
            ErrorType.NotFound,
            "resource.not_found",
            $"{resource} was not found.");

    /// <summary>Создаёт результат с отказом в доступе.</summary>
    /// <typeparam name="T">Ожидаемый тип успешного значения.</typeparam>
    /// <returns>Результат с ошибкой недостаточных прав.</returns>
    public static Result<T> Forbidden<T>() =>
        Result<T>.Failure(
            ErrorType.Forbidden,
            "auth.forbidden",
            "You do not have permission to perform this action.");

    /// <summary>Создаёт результат с конфликтом состояния.</summary>
    /// <typeparam name="T">Ожидаемый тип успешного значения.</typeparam>
    /// <param name="code">Стабильный код конфликта.</param>
    /// <param name="message">Описание конфликта.</param>
    /// <returns>Результат с ошибкой конфликта.</returns>
    public static Result<T> Conflict<T>(string code, string message) =>
        Result<T>.Failure(ErrorType.Conflict, code, message);
}
