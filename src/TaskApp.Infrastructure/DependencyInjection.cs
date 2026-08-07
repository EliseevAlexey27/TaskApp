using System.Text;
using Hangfire;
using Hangfire.PostgreSql;
using MassTransit;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.IdentityModel.Tokens;
using TaskApp.Application.Common;
using TaskApp.Infrastructure.Auth;
using TaskApp.Infrastructure.Caching;
using TaskApp.Infrastructure.Messaging;
using TaskApp.Infrastructure.Notifications;
using TaskApp.Infrastructure.Persistence;
using TaskApp.Infrastructure.Scheduling;

namespace TaskApp.Infrastructure;

public static class DependencyInjection
{
    public static async Task MigrateDatabaseAsync(
        this IServiceProvider services,
        CancellationToken ct = default)
    {
        await using var scope = services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync(ct);
    }

    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        AddPersistence(services, configuration);
        var jwt = configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>()
            ?? throw new InvalidOperationException("Секция конфигурации Jwt обязательна.");
        if (Encoding.UTF8.GetByteCount(jwt.SigningKey) < 32)
        {
            throw new InvalidOperationException("Параметр Jwt:SigningKey должен содержать не менее 32 байт UTF-8.");
        }

        services.Configure<JwtOptions>(configuration.GetSection(JwtOptions.SectionName));
        services.AddSingleton<IPasswordService, PasswordService>();
        services.AddSingleton<ITokenService, TokenService>();
        var redis = configuration.GetConnectionString("Redis") ?? "localhost:6379,abortConnect=false";
        services.AddSingleton<ITaskReadCache>(provider =>
            new RedisTaskReadCache(redis, provider.GetRequiredService<Microsoft.Extensions.Logging.ILogger<RedisTaskReadCache>>()));
        var rabbit = configuration.GetSection(RabbitOptions.SectionName).Get<RabbitOptions>() ?? new RabbitOptions();
        if (rabbit.PublisherEnabled)
        {
            AddMassTransitPublisher(services, rabbit, HealthStatus.Degraded);
            services.AddHostedService<OutboxPublisher>();
        }
        services
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.MapInboundClaims = false;
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwt.Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwt.Audience,
                    ValidateLifetime = true,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.SigningKey)),
                    ClockSkew = TimeSpan.FromSeconds(30),
                    NameClaimType = "name"
                };
            });

        services
            .AddAuthorizationBuilder()
            .AddPolicy("SystemAdmin", policy => policy.RequireClaim("system_admin", "true"));

        return services;
    }

    public static IServiceCollection AddNotifierInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        AddPersistence(services, configuration);
        var rabbit = configuration.GetSection(RabbitOptions.SectionName).Get<RabbitOptions>() ?? new RabbitOptions();
        services.Configure<RabbitOptions>(configuration.GetSection(RabbitOptions.SectionName));
        services.Configure<NotificationOptions>(configuration.GetSection(NotificationOptions.SectionName));
        services.AddSingleton<INotificationChannel, LocalEmailAdapter>();
        services.AddHttpClient<INotificationChannel, SlackWebhookAdapter>();
        services.AddScoped<NotificationDispatcher>();
        AddMassTransitNotifier(services, rabbit);
        return services;
    }

    public static IServiceCollection AddSchedulerInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        AddPersistence(services, configuration);
        var rabbit = configuration.GetSection(RabbitOptions.SectionName).Get<RabbitOptions>() ?? new RabbitOptions();
        AddMassTransitPublisher(services, rabbit, HealthStatus.Unhealthy);
        services.AddScoped<IDeadlineNotificationService, DeadlineNotificationService>();
        AddHangfireStorage(services);
        services.AddHangfireServer(options => options.WorkerCount = 1);
        services.AddScoped<DeadlineScanJob>();
        services.AddHostedService<OutboxPublisher>();
        return services;
    }

    public static IServiceCollection AddHangfireDashboardInfrastructure(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        AddHangfireStorage(services);
        return services;
    }

    private static void AddHangfireStorage(IServiceCollection services)
    {
        services.AddHangfire((provider, options) =>
        {
            var currentConfiguration = provider.GetRequiredService<IConfiguration>();
            options.UsePostgreSqlStorage(storage =>
                storage.UseNpgsqlConnection(RequiredDatabase(currentConfiguration)));
        });
    }

    private static void AddPersistence(IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<AppDbContext>(options => options.UseNpgsql(RequiredDatabase(configuration)));
        services.AddScoped<IUnitOfWork>(provider => provider.GetRequiredService<AppDbContext>());
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<IWorkspaceRepository, WorkspaceRepository>();
        services.AddScoped<IInvitationRepository, InvitationRepository>();
        services.AddScoped<ITaskRepository, TaskRepository>();
        services.AddScoped<ICommentRepository, CommentRepository>();
        services.AddScoped<IRefreshTokenRepository, RefreshTokenRepository>();
        services.AddSingleton<IClock, SystemClock>();
    }

    private static void AddMassTransitPublisher(
        IServiceCollection services,
        RabbitOptions options,
        HealthStatus failureStatus)
    {
        services.AddMassTransit(bus =>
        {
            ConfigureMassTransitHealthCheck(bus, failureStatus);
            bus.UsingRabbitMq((_, rabbit) => rabbit.Host(new Uri(options.ConnectionString)));
        });
    }

    private static void AddMassTransitNotifier(IServiceCollection services, RabbitOptions options)
    {
        services.AddMassTransit(bus =>
        {
            ConfigureMassTransitHealthCheck(bus, HealthStatus.Unhealthy);
            bus.AddConsumer<WorkspaceInvitationCreatedConsumer>();
            bus.AddConsumer<TaskAssignedConsumer>();
            bus.AddConsumer<TaskDeadlineApproachingConsumer>();
            bus.UsingRabbitMq((context, rabbit) =>
            {
                rabbit.Host(new Uri(options.ConnectionString));
                rabbit.ReceiveEndpoint(RabbitTopology.NotifierQueue, endpoint =>
                {
                    endpoint.Durable = true;
                    endpoint.AutoDelete = false;
                    endpoint.PrefetchCount = 8;
                    endpoint.UseMessageRetry(retry => retry.Interval(
                        options.MaxRetries,
                        TimeSpan.FromMilliseconds(options.RetryDelayMilliseconds)));
                    endpoint.ConfigureConsumer<WorkspaceInvitationCreatedConsumer>(context);
                    endpoint.ConfigureConsumer<TaskAssignedConsumer>(context);
                    endpoint.ConfigureConsumer<TaskDeadlineApproachingConsumer>(context);
                });
            });
        });
    }

    private static void ConfigureMassTransitHealthCheck(
        IBusRegistrationConfigurator bus,
        HealthStatus failureStatus)
    {
        bus.ConfigureHealthCheckOptions(options =>
        {
            options.Name = "rabbitmq";
            options.MinimalFailureStatus = failureStatus;
            options.Tags.Add("taskapp-ready");
            options.Tags.Add("dependency");
        });
    }

    private static string RequiredDatabase(IConfiguration configuration) =>
        configuration.GetConnectionString("Database")
        ?? throw new InvalidOperationException("Параметр ConnectionStrings:Database обязателен.");
}
