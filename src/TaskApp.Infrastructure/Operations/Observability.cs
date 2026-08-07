using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using OpenTelemetry.Logs;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;

namespace TaskApp.Infrastructure.Operations;

/// <summary>Настраивает единый OpenTelemetry pipeline для процессов TaskApp.</summary>
public static class ObservabilityExtensions
{
    /// <summary>Добавляет traces и metrics с опциональным OTLP exporter.</summary>
    public static IServiceCollection AddTaskAppObservability(
        this IServiceCollection services,
        IConfiguration configuration,
        string serviceName,
        bool instrumentAspNetCore = true)
    {
        var endpoint = OtlpEndpoint(configuration);
        services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(serviceName))
            .WithTracing(tracing =>
            {
                tracing.AddHttpClientInstrumentation();
                if (instrumentAspNetCore)
                {
                    tracing.AddAspNetCoreInstrumentation(options =>
                        options.Filter = context => !context.Request.Path.StartsWithSegments("/health"));
                }

                if (endpoint is not null)
                {
                    tracing.AddOtlpExporter(options => options.Endpoint = endpoint);
                }
            })
            .WithMetrics(metrics =>
            {
                metrics.AddMeter(
                    "Microsoft.AspNetCore.Hosting",
                    "Microsoft.AspNetCore.Server.Kestrel",
                    "System.Net.Http");
                metrics.AddHttpClientInstrumentation();
                if (instrumentAspNetCore)
                {
                    metrics.AddAspNetCoreInstrumentation();
                }

                if (endpoint is not null)
                {
                    metrics.AddOtlpExporter(options => options.Endpoint = endpoint);
                }
            });
        return services;
    }

    /// <summary>Добавляет OTLP log exporter, когда задан endpoint коллектора.</summary>
    public static ILoggingBuilder AddTaskAppOpenTelemetryLogging(
        this ILoggingBuilder logging,
        IConfiguration configuration)
    {
        var endpoint = OtlpEndpoint(configuration);
        if (endpoint is null)
        {
            return logging;
        }

        logging.AddOpenTelemetry(options =>
        {
            options.IncludeFormattedMessage = true;
            options.IncludeScopes = true;
            options.AddOtlpExporter(exporter => exporter.Endpoint = endpoint);
        });
        return logging;
    }

    private static Uri? OtlpEndpoint(IConfiguration configuration)
    {
        var value = configuration["Observability:OtlpEndpoint"]
            ?? configuration["OTEL_EXPORTER_OTLP_ENDPOINT"];
        return string.IsNullOrWhiteSpace(value) ? null : new Uri(value, UriKind.Absolute);
    }
}
