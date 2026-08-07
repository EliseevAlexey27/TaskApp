using MassTransit;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;
using TaskApp.Application.Integration;
using TaskApp.Application.Tasks;
using TaskApp.Domain.Tasks;
using TaskApp.Domain.Users;
using TaskApp.Domain.Workspaces;
using TaskApp.Infrastructure;
using TaskApp.Infrastructure.Caching;
using TaskApp.Infrastructure.Messaging;
using TaskApp.Infrastructure.Notifications;
using TaskApp.Infrastructure.Persistence;
using TaskApp.Infrastructure.Scheduling;
using Testcontainers.PostgreSql;
using Testcontainers.RabbitMq;
using Testcontainers.Redis;

namespace TaskApp.IntegrationTests;

/// <summary>Проверяет критические гарантии PostgreSQL Outbox/Inbox, deadline и RabbitMQ.</summary>
public sealed class Stage3InfrastructureTests : IAsyncLifetime
{
    private readonly PostgreSqlContainer _database = new PostgreSqlBuilder("postgres:18.4")
        .WithDatabase("taskapp_stage3_tests")
        .WithUsername("postgres")
        .WithPassword("postgres")
        .Build();
    private readonly RabbitMqContainer _rabbit = new RabbitMqBuilder("rabbitmq:4.1-alpine").Build();
    private ServiceProvider _services = null!;

    /// <summary>Запускает реальные PostgreSQL и RabbitMQ и применяет миграции.</summary>
    public async Task InitializeAsync()
    {
        await Task.WhenAll(_database.StartAsync(), _rabbit.StartAsync());
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Database"] = _database.GetConnectionString(),
                ["RabbitMq:ConnectionString"] = _rabbit.GetConnectionString(),
                ["RabbitMq:MaxRetries"] = "3",
                ["RabbitMq:RetryDelayMilliseconds"] = "100"
            })
            .Build();
        var services = new ServiceCollection().AddLogging();
        services.AddNotifierInfrastructure(configuration);
        services.RemoveAll<INotificationChannel>();
        services.AddSingleton<ControllableNotificationChannel>();
        services.AddSingleton<INotificationChannel>(provider =>
            provider.GetRequiredService<ControllableNotificationChannel>());
        _services = services.BuildServiceProvider();
        await using var scope = _services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
        await _services.GetRequiredService<IBusControl>().StartAsync();
    }

    /// <summary>Проверяет атомарное создание Outbox-контракта без invitation token.</summary>
    [Fact]
    public async Task Invitation_and_secret_free_outbox_are_saved_together()
    {
        // Создаём владельца, workspace и приглашение одним SaveChanges.
        await using var scope = _services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = DateTime.UtcNow;
        var owner = User.Create($"owner-{Guid.NewGuid():N}@example.com", "Owner", "hash");
        db.Users.Add(owner);
        await db.SaveChangesAsync();
        var workspace = Workspace.Create("Outbox", owner.Id, now);
        db.Workspaces.Add(workspace);
        await db.SaveChangesAsync();
        var secretHash = new string('A', 64);
        var invitation = WorkspaceInvitation.Create(
            workspace.Id, owner.Id, $"invite-{Guid.NewGuid():N}@example.com", secretHash, now.AddDays(7), now);
        db.Invitations.Add(invitation);
        await db.SaveChangesAsync();

        // Строка Outbox существует после того же коммита и не содержит хеш/сырой токен.
        var message = await db.OutboxMessages.SingleAsync(x => x.WorkspaceId == workspace.Id);
        Assert.Equal(nameof(WorkspaceInvitationCreatedV1), message.EventType);
        Assert.DoesNotContain(secretHash, message.Payload, StringComparison.Ordinal);
        Assert.Contains(invitation.Id.ToString(), message.Payload, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Проверяет Inbox/idempotency отдельно для канала доставки.</summary>
    [Fact]
    public async Task Inbox_prevents_duplicate_channel_delivery()
    {
        // Подготавливаем адресата и дважды передаём один контракт dispatcher'у.
        await using var scope = _services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var user = User.Create($"recipient-{Guid.NewGuid():N}@example.com", "Recipient", "hash");
        db.Users.Add(user);
        await db.SaveChangesAsync();
        var channel = new CountingChannel();
        var dispatcher = new NotificationDispatcher(db, [channel]);
        var message = new TaskAssignedV1(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), user.Id, DateTime.UtcNow);

        await dispatcher.DispatchAsync(message, CancellationToken.None);
        await dispatcher.DispatchAsync(message, CancellationToken.None);

        // Повторная доставка подтверждается из Inbox без второго внешнего вызова.
        Assert.Equal(1, channel.Calls);
        Assert.NotNull((await db.InboxMessages.SingleAsync(x => x.EventId == message.EventId)).ProcessedAt);
    }

    /// <summary>Проверяет дедупликацию deadline-события по задаче, сроку и окну.</summary>
    [Fact]
    public async Task Deadline_scan_creates_exactly_one_event_for_same_due_date()
    {
        // Сохраняем назначенную задачу, срок которой попадает в ближайшие 24 часа.
        await using var scope = _services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var now = DateTime.UtcNow;
        var owner = User.Create($"deadline-{Guid.NewGuid():N}@example.com", "Deadline", "hash");
        db.Users.Add(owner);
        await db.SaveChangesAsync();
        var workspace = Workspace.Create("Deadlines", owner.Id, now);
        db.Workspaces.Add(workspace);
        await db.SaveChangesAsync();
        var task = TaskItem.Create(workspace.Id, owner.Id, "Due soon", null, TaskPriority.High, now.AddHours(2), now);
        task.Assign(owner.Id, now);
        db.Tasks.Add(task);
        await db.SaveChangesAsync();
        var service = new DeadlineNotificationService(db, new TaskRepository(db));

        var first = await service.CreateApproachingEventsAsync(now, TimeSpan.FromHours(24), CancellationToken.None);
        var second = await service.CreateApproachingEventsAsync(now, TimeSpan.FromHours(24), CancellationToken.None);

        // Уникальный marker и Outbox-событие создаются только первым запуском.
        Assert.Equal(1, first);
        Assert.Equal(0, second);
        Assert.Equal(1, await db.DeadlineNotifications.CountAsync(x => x.TaskId == task.Id));
        Assert.Equal(1, await db.OutboxMessages.CountAsync(x =>
            x.EventType == nameof(TaskDeadlineApproachingV1) && x.WorkspaceId == workspace.Id));
    }

    /// <summary>Проверяет публикацию Outbox через MassTransit и обработку отдельным consumer.</summary>
    [Fact]
    public async Task TaskAssigned_outbox_is_published_by_MassTransit_and_consumed_by_notifier()
    {
        _services.GetRequiredService<ControllableNotificationChannel>().ShouldFail = false;
        // Сохраняем событие и запускаем один детерминированный batch publisher.
        Guid eventId;
        await using (var scope = _services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var now = DateTime.UtcNow;
            var owner = User.Create($"rabbit-{Guid.NewGuid():N}@example.com", "Rabbit", "hash");
            db.Users.Add(owner);
            await db.SaveChangesAsync();
            var workspace = Workspace.Create("Rabbit", owner.Id, now);
            db.Workspaces.Add(workspace);
            await db.SaveChangesAsync();
            var task = TaskItem.Create(
                workspace.Id, owner.Id, "MassTransit task", null, TaskPriority.High, now.AddDays(1), now);
            task.Assign(owner.Id, now);
            db.Tasks.Add(task);
            await db.SaveChangesAsync();
            eventId = await db.OutboxMessages
                .Where(x => x.WorkspaceId == workspace.Id && x.EventType == nameof(TaskAssignedV1))
                .Select(x => x.Id)
                .SingleAsync();
        }

        var publisher = new OutboxPublisher(
            _services.GetRequiredService<IServiceScopeFactory>(),
            _services.GetRequiredService<IBus>(),
            NullLogger<OutboxPublisher>.Instance);
        Assert.True(await publisher.PublishBatchAsync(CancellationToken.None) > 0);

        // Отдельный MassTransit consumer подтверждает сообщение только после записи channel-level Inbox.
        InboxMessage? inbox = null;
        for (var attempt = 0; attempt < 100 && inbox is null; attempt++)
        {
            await Task.Delay(100);
            await using var scope = _services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            inbox = await db.InboxMessages.AsNoTracking().SingleOrDefaultAsync(message =>
                message.EventId == eventId && message.Channel == "email");
        }
        Assert.NotNull(inbox?.ProcessedAt);

        await using var verificationScope = _services.CreateAsyncScope();
        var verificationDb = verificationScope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.NotNull((await verificationDb.OutboxMessages.SingleAsync(x => x.Id == eventId)).ProcessedAt);
    }

    /// <summary>Проверяет три MassTransit retry и перенос исчерпанного сообщения в error/DLQ.</summary>
    [Fact]
    public async Task MassTransit_retries_failed_consumer_and_moves_message_to_error_queue()
    {
        // Подготавливаем адресата и временно заставляем обязательный email-канал завершаться ошибкой.
        Guid userId;
        await using (var scope = _services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var user = User.Create($"retry-{Guid.NewGuid():N}@example.com", "Retry", "hash");
            db.Users.Add(user);
            await db.SaveChangesAsync();
            userId = user.Id;
        }
        var channelAdapter = _services.GetRequiredService<ControllableNotificationChannel>();
        channelAdapter.ShouldFail = true;
        var integrationEvent = new TaskAssignedV1(
            Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), userId, DateTime.UtcNow);

        await _services.GetRequiredService<IPublishEndpoint>().Publish(integrationEvent);

        // Initial delivery и три retry должны оставить четыре попытки в Inbox.
        InboxMessage? inbox = null;
        for (var attempt = 0; attempt < 150 && (inbox is null || inbox.AttemptCount < 4); attempt++)
        {
            await Task.Delay(100);
            await using var scope = _services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            inbox = await db.InboxMessages.AsNoTracking().SingleOrDefaultAsync(message =>
                message.EventId == integrationEvent.EventId && message.Channel == "email");
        }
        Assert.Equal(4, inbox?.AttemptCount);
        Assert.Null(inbox?.ProcessedAt);

        // После исчерпания retry MassTransit помещает исходное сообщение в durable endpoint error queue.
        var factory = new ConnectionFactory { Uri = new Uri(_rabbit.GetConnectionString()) };
        await using var connection = await factory.CreateConnectionAsync();
        uint errorMessages = 0;
        for (var attempt = 0; attempt < 50 && errorMessages == 0; attempt++)
        {
            await Task.Delay(100);
            await using var rabbitChannel = await connection.CreateChannelAsync();
            try
            {
                errorMessages = (await rabbitChannel.QueueDeclarePassiveAsync(RabbitTopology.NotifierErrorQueue))
                    .MessageCount;
            }
            catch (OperationInterruptedException exception) when (exception.ShutdownReason?.ReplyCode == 404)
            {
                // Error queue создаётся MassTransit асинхронно после исчерпания retries; продолжаем ожидание.
            }
        }
        Assert.True(errorMessages > 0);
        channelAdapter.ShouldFail = false;
    }

    /// <summary>Освобождает provider и тестовые контейнеры.</summary>
    public async Task DisposeAsync()
    {
        await _services.GetRequiredService<IBusControl>().StopAsync();
        await _services.DisposeAsync();
        await Task.WhenAll(_rabbit.DisposeAsync().AsTask(), _database.DisposeAsync().AsTask());
    }

    private sealed class CountingChannel : INotificationChannel
    {
        public string Name => "email";
        public bool IsEnabled => true;
        public int Calls { get; private set; }
        public Task SendAsync(IIntegrationEventV1 integrationEvent, string recipientEmail, CancellationToken ct)
        {
            Calls++;
            return Task.CompletedTask;
        }
    }

    private sealed class ControllableNotificationChannel : INotificationChannel
    {
        public string Name => "email";
        public bool IsEnabled => true;
        public bool ShouldFail { get; set; }

        public Task SendAsync(IIntegrationEventV1 integrationEvent, string recipientEmail, CancellationToken ct) =>
            ShouldFail
                ? Task.FromException(new InvalidOperationException("Преднамеренная ошибка тестового email-канала."))
                : Task.CompletedTask;
    }
}

/// <summary>Проверяет Redis-кеш и безопасный fallback при потере Redis.</summary>
public sealed class RedisCacheIntegrationTests : IAsyncLifetime
{
    private readonly RedisContainer _redis = new RedisBuilder("redis:8.2-alpine").Build();

    /// <summary>Запускает настоящий Redis.</summary>
    public Task InitializeAsync() => _redis.StartAsync();

    /// <summary>Проверяет cache hit, versioned invalidation и fallback без исключения.</summary>
    [Fact]
    public async Task Cache_invalidates_and_falls_back_when_redis_is_unavailable()
    {
        // Сохраняем DTO и подтверждаем cache hit до invalidation.
        await using var cache = new RedisTaskReadCache(
            _redis.GetConnectionString(), NullLogger<RedisTaskReadCache>.Instance);
        var workspaceId = Guid.NewGuid();
        var dto = new TaskDto(Guid.NewGuid(), workspaceId, Guid.NewGuid(), null, "Cached", null,
            TaskItemStatus.Todo, TaskPriority.Medium, null, DateTime.UtcNow, DateTime.UtcNow);
        await cache.SetTaskAsync(workspaceId, dto, CancellationToken.None);
        Assert.Equal(dto, await cache.GetTaskAsync(workspaceId, dto.Id, CancellationToken.None));

        await cache.InvalidateWorkspaceAsync(workspaceId, CancellationToken.None);
        Assert.Null(await cache.GetTaskAsync(workspaceId, dto.Id, CancellationToken.None));

        // После остановки Redis адаптер возвращает cache miss, позволяя handler читать PostgreSQL.
        await _redis.StopAsync();
        Assert.Null(await cache.GetTaskAsync(workspaceId, dto.Id, CancellationToken.None));
    }

    /// <summary>Удаляет Redis-контейнер.</summary>
    public async Task DisposeAsync() => await _redis.DisposeAsync();
}
