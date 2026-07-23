using FluentValidation;
using MediatR;
using Microsoft.Extensions.DependencyInjection;

namespace TaskApp.Application;

/// <summary>
/// Регистрирует handlers, validators и pipeline behaviors слоя Application.
/// </summary>
public static class DependencyInjection
{
    /// <summary>
    /// Добавляет сервисы Application TaskApp в dependency injection.
    /// </summary>
    /// <param name="services">Коллекция сервисов.</param>
    /// <returns>Та же коллекция сервисов для цепочки вызовов.</returns>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddMediatR(c => c.RegisterServicesFromAssembly(typeof(DependencyInjection).Assembly));
        services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly);
        services.AddTransient(typeof(IPipelineBehavior<,>), typeof(ValidationBehavior<,>));
        return services;
    }
}

/// <summary>
/// Запускает все FluentValidation validators перед передачей запроса в handler.
/// </summary>
/// <typeparam name="TRequest">Тип запроса MediatR.</typeparam>
/// <typeparam name="TResponse">Тип ответа MediatR.</typeparam>
/// <param name="validators">Validators, зарегистрированные для типа запроса.</param>
public sealed class ValidationBehavior<TRequest, TResponse>(IEnumerable<IValidator<TRequest>> validators)
    : IPipelineBehavior<TRequest, TResponse> where TRequest : notnull
{
    /// <inheritdoc />
    public async Task<TResponse> Handle(TRequest request, RequestHandlerDelegate<TResponse> next, CancellationToken ct)
    {
        if (validators.Any())
        {
            var context = new ValidationContext<TRequest>(request);
            var failures = (await Task.WhenAll(validators.Select(v => v.ValidateAsync(context, ct))))
                .SelectMany(x => x.Errors).Where(x => x is not null).ToArray();
            if (failures.Length > 0)
            {
                throw new ValidationException(failures);
            }
        }
        return await next(ct);
    }
}
