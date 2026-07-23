using System.Security.Claims;
using FluentValidation;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using TaskApp.Application.Common;

namespace TaskApp.Api;

/// <summary>
/// Предоставляет Application данные текущего пользователя из HTTP claims.
/// </summary>
/// <param name="accessor">Средство доступа к текущему HTTP-контексту.</param>
public sealed class CurrentUser(IHttpContextAccessor accessor) : ICurrentUser
{
    private ClaimsPrincipal User => accessor.HttpContext?.User ?? new ClaimsPrincipal();

    /// <summary>Возвращает признак аутентификации текущего запроса.</summary>
    public bool IsAuthenticated => User.Identity?.IsAuthenticated == true;

    /// <summary>Возвращает идентификатор пользователя из claim <c>sub</c>.</summary>
    public Guid UserId => Guid.TryParse(User.FindFirstValue("sub"), out var id) ? id : Guid.Empty;
}

/// <summary>
/// Преобразует необработанные исключения API в ответы Problem Details.
/// </summary>
/// <param name="problems">Сервис записи Problem Details.</param>
/// <param name="environment">Текущее окружение приложения.</param>
public sealed class ApiExceptionHandler(IProblemDetailsService problems, IHostEnvironment environment) : IExceptionHandler
{
    /// <inheritdoc />
    public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken ct)
    {
        var (status, title, detail, extensions) = exception switch
        {
            ValidationException validation => (
                StatusCodes.Status400BadRequest,
                "Ошибка валидации",
                "Обнаружена одна или несколько ошибок валидации.",
                CreateValidationExtensions(validation)),
            Domain.Common.DomainException domain => (
                StatusCodes.Status400BadRequest,
                "Нарушение бизнес-правила",
                domain.Message,
                EmptyExtensions()),
            ArgumentException argument => (
                StatusCodes.Status400BadRequest,
                "Некорректный запрос",
                argument.Message,
                EmptyExtensions()),
            _ => (
                StatusCodes.Status500InternalServerError,
                "Непредвиденная ошибка",
                environment.IsDevelopment() ? exception.Message : "Произошла непредвиденная ошибка.",
                EmptyExtensions())
        };

        context.Response.StatusCode = status;
        var problem = new ProblemDetails
        {
            Status = status,
            Title = title,
            Detail = detail,
            Extensions = extensions
        };

        return await problems.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = context,
            ProblemDetails = problem
        });
    }

    private static Dictionary<string, object?> CreateValidationExtensions(ValidationException exception) =>
        new()
        {
            ["errors"] = exception.Errors
                .GroupBy(error => error.PropertyName)
                .ToDictionary(
                    group => group.Key,
                    group => group.Select(error => error.ErrorMessage).ToArray())
        };

    private static Dictionary<string, object?> EmptyExtensions() => [];
}

/// <summary>
/// Преобразует типизированные результаты Application в HTTP-ответы Minimal API.
/// </summary>
public static class ApiResults
{
    /// <summary>
    /// Преобразует успешный результат или ошибку Application в HTTP-ответ.
    /// </summary>
    /// <typeparam name="T">Тип успешного значения.</typeparam>
    /// <param name="result">Результат use case.</param>
    /// <param name="success">Необязательная функция создания успешного HTTP-ответа.</param>
    /// <returns>HTTP-результат с соответствующим статусом и телом.</returns>
    public static IResult ToHttp<T>(this Result<T> result, Func<T, IResult>? success = null)
    {
        if (result.IsSuccess)
        {
            return success?.Invoke(result.Value!) ?? Results.Ok(result.Value);
        }

        var error = result.Error!;
        var status = error.Type switch
        {
            ErrorType.Validation => StatusCodes.Status400BadRequest,
            ErrorType.Unauthorized => StatusCodes.Status401Unauthorized,
            ErrorType.Forbidden => StatusCodes.Status403Forbidden,
            ErrorType.NotFound => StatusCodes.Status404NotFound,
            ErrorType.Conflict => StatusCodes.Status409Conflict,
            _ => StatusCodes.Status500InternalServerError
        };

        return Results.Problem(statusCode: status, title: error.Code, detail: error.Message);
    }
}
