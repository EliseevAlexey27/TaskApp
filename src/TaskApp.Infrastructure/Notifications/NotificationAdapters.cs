using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TaskApp.Application.Integration;
using TaskApp.Infrastructure.Persistence;

namespace TaskApp.Infrastructure.Notifications;

public sealed class NotificationOptions
{
    public const string SectionName = "Notifications";
    public string? SlackWebhookUrl { get; set; }
}

public interface INotificationChannel
{
    string Name { get; }
    bool IsEnabled { get; }
    Task SendAsync(IIntegrationEventV1 integrationEvent, string recipientEmail, CancellationToken ct);
}

public sealed class LocalEmailAdapter(ILogger<LocalEmailAdapter> logger) : INotificationChannel
{
    private static readonly Action<ILogger, string, Guid, string, Exception?> _emailPrepared =
        LoggerMessage.Define<string, Guid, string>(
            LogLevel.Information,
            new EventId(5001, nameof(LocalEmailAdapter)),
            "Локальное email-уведомление {EventType}/{EventId} подготовлено для {Recipient}; секреты и тело письма не логируются.");

    public string Name => "email";
    public bool IsEnabled => true;

    public Task SendAsync(IIntegrationEventV1 integrationEvent, string recipientEmail, CancellationToken ct)
    {
        _emailPrepared(
            logger,
            integrationEvent.GetType().Name,
            integrationEvent.EventId,
            recipientEmail,
            null);
        return Task.CompletedTask;
    }
}

public sealed class SlackWebhookAdapter(HttpClient client, IOptions<NotificationOptions> options) : INotificationChannel
{
    public string Name => "slack";
    public bool IsEnabled => Uri.TryCreate(options.Value.SlackWebhookUrl, UriKind.Absolute, out _);

    public async Task SendAsync(IIntegrationEventV1 integrationEvent, string recipientEmail, CancellationToken ct)
    {
        if (!IsEnabled)
        {
            return;
        }

        using var response = await client.PostAsJsonAsync(
            options.Value.SlackWebhookUrl,
            new { text = $"TaskApp: {integrationEvent.GetType().Name} ({integrationEvent.EventId:D})" },
            ct);
        response.EnsureSuccessStatusCode();
    }
}

public sealed class NotificationDispatcher(
    AppDbContext db,
    IEnumerable<INotificationChannel> channels)
{
    public async Task DispatchAsync(IIntegrationEventV1 integrationEvent, CancellationToken ct)
    {
        var recipient = await ResolveRecipientAsync(integrationEvent, ct);
        foreach (var channel in channels.Where(channel => channel.IsEnabled))
        {
            await DispatchChannelAsync(integrationEvent, recipient, channel, ct);
        }
    }

    private async Task DispatchChannelAsync(
        IIntegrationEventV1 integrationEvent,
        string recipient,
        INotificationChannel channel,
        CancellationToken ct)
    {
        var inbox = await db.InboxMessages.SingleOrDefaultAsync(
            message => message.EventId == integrationEvent.EventId && message.Channel == channel.Name,
            ct);
        if (inbox?.ProcessedAt is not null)
        {
            return;
        }

        inbox ??= new InboxMessage
        {
            EventId = integrationEvent.EventId,
            Channel = channel.Name,
            EventType = integrationEvent.GetType().Name,
            ReceivedAt = DateTime.UtcNow
        };
        if (db.Entry(inbox).State == EntityState.Detached)
        {
            db.InboxMessages.Add(inbox);
        }
        inbox.AttemptCount++;
        await db.SaveChangesAsync(ct);

        try
        {
            await channel.SendAsync(integrationEvent, recipient, ct);
            inbox.ProcessedAt = DateTime.UtcNow;
            inbox.Error = null;
            await db.SaveChangesAsync(ct);
        }
        catch (Exception exception)
        {
            inbox.Error = exception.Message[..Math.Min(exception.Message.Length, 4000)];
            await db.SaveChangesAsync(ct);
            throw;
        }
    }

    private async Task<string> ResolveRecipientAsync(IIntegrationEventV1 integrationEvent, CancellationToken ct) =>
        integrationEvent switch
        {
            WorkspaceInvitationCreatedV1 invitation => invitation.InvitedEmail,
            TaskAssignedV1 assigned => await UserEmailAsync(assigned.AssigneeUserId, ct),
            TaskDeadlineApproachingV1 deadline => await UserEmailAsync(deadline.AssigneeUserId, ct),
            _ => throw new InvalidOperationException($"Получатель для {integrationEvent.GetType().Name} не определён.")
        };

    private async Task<string> UserEmailAsync(Guid userId, CancellationToken ct) =>
        await db.Users.Where(user => user.Id == userId).Select(user => user.Email).SingleAsync(ct);
}
