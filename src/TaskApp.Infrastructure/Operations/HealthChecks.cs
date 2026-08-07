using System.Data.Common;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using StackExchange.Redis;
using TaskApp.Infrastructure.Persistence;

namespace TaskApp.Infrastructure.Operations;

/// <summary>Регистрирует и публикует operational health checks TaskApp.</summary>
public static class HealthCheckExtensions
{
    /// <summary>Добавляет проверки зависимостей API.</summary>
    public static IServiceCollection AddTaskAppApiHealthChecks(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var checks = AddCommonChecks(services, configuration);
        var redis = configuration.GetConnectionString("Redis");
        if (!string.IsNullOrWhiteSpace(redis))
        {
            services.AddSingleton(new RedisHealthCheck(redis));
            checks.AddCheck<RedisHealthCheck>(
                "redis",
                failureStatus: HealthStatus.Degraded,
                tags: ["taskapp-ready", "dependency"],
                timeout: TimeSpan.FromSeconds(2));
        }

        return services;
    }

    /// <summary>Добавляет обязательные проверки зависимостей worker-процесса.</summary>
    public static IServiceCollection AddTaskAppWorkerHealthChecks(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        AddCommonChecks(services, configuration);
        return services;
    }

    /// <summary>Публикует совместимый endpoint и отдельные liveness/readiness endpoints.</summary>
    public static IEndpointRouteBuilder MapTaskAppHealthChecks(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapHealthChecks("/health/live", new HealthCheckOptions
        {
            Predicate = check => check.Tags.Contains("taskapp-live"),
            ResponseWriter = WriteResponseAsync
        }).AllowAnonymous();
        endpoints.MapHealthChecks("/health/ready", new HealthCheckOptions
        {
            Predicate = check => check.Tags.Contains("taskapp-ready"),
            ResponseWriter = WriteResponseAsync
        }).AllowAnonymous();
        endpoints.MapHealthChecks("/health", new HealthCheckOptions
        {
            Predicate = check => check.Tags.Contains("taskapp-ready"),
            ResponseWriter = WriteResponseAsync
        }).AllowAnonymous();
        return endpoints;
    }

    private static IHealthChecksBuilder AddCommonChecks(
        IServiceCollection services,
        IConfiguration configuration)
    {
        _ = configuration.GetConnectionString("Database")
            ?? throw new InvalidOperationException("Параметр ConnectionStrings:Database обязателен.");
        services.AddSingleton<PostgreSqlHealthCheck>();

        return services.AddHealthChecks()
            .AddCheck("self", () => HealthCheckResult.Healthy(), tags: ["taskapp-live"])
            .AddCheck<PostgreSqlHealthCheck>(
                "postgresql",
                failureStatus: HealthStatus.Unhealthy,
                tags: ["taskapp-ready", "dependency"],
                timeout: TimeSpan.FromSeconds(2));
    }

    private static Task WriteResponseAsync(HttpContext context, HealthReport report)
    {
        context.Response.ContentType = "application/json; charset=utf-8";
        var payload = new
        {
            status = report.Status.ToString().ToLowerInvariant(),
            durationMilliseconds = Math.Round(report.TotalDuration.TotalMilliseconds, 2),
            checks = report.Entries.ToDictionary(
                entry => entry.Key,
                entry => new
                {
                    status = entry.Value.Status.ToString().ToLowerInvariant(),
                    durationMilliseconds = Math.Round(entry.Value.Duration.TotalMilliseconds, 2)
                })
        };
        return context.Response.WriteAsync(JsonSerializer.Serialize(payload));
    }
}

internal sealed class PostgreSqlHealthCheck(IServiceScopeFactory scopeFactory) : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var database = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            return await database.Database.CanConnectAsync(cancellationToken)
                ? HealthCheckResult.Healthy()
                : new HealthCheckResult(context.Registration.FailureStatus);
        }
        catch (Exception exception) when (exception is DbException or TimeoutException or InvalidOperationException)
        {
            return new HealthCheckResult(context.Registration.FailureStatus, exception: exception);
        }
    }
}

internal sealed class RedisHealthCheck : IHealthCheck
{
    private readonly ConfigurationOptions _options;

    public RedisHealthCheck(string connectionString)
    {
        _options = ConfigurationOptions.Parse(connectionString);
        _options.AbortOnConnectFail = false;
        _options.ConnectTimeout = 500;
        _options.AsyncTimeout = 500;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await using var connection = await ConnectionMultiplexer
                .ConnectAsync(_options)
                .WaitAsync(cancellationToken);
            await connection.GetDatabase().PingAsync().WaitAsync(cancellationToken);
            return HealthCheckResult.Healthy();
        }
        catch (Exception exception) when (exception is RedisException
            or TimeoutException
            or InvalidOperationException
            or OperationCanceledException)
        {
            return new HealthCheckResult(context.Registration.FailureStatus, exception: exception);
        }
    }
}
