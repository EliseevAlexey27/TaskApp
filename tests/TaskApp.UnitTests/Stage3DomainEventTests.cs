using TaskApp.Domain.Common;
using TaskApp.Domain.Tasks;
using TaskApp.Domain.Workspaces;

namespace TaskApp.UnitTests;

/// <summary>Проверяет доменные события и защиту от лишних событий этапа 3.</summary>
public sealed class Stage3DomainEventTests
{
    /// <summary>Проверяет, что повторное назначение тому же исполнителю не создаёт дубль события.</summary>
    [Fact]
    public void Assign_raises_event_only_when_assignee_changes()
    {
        // Создаём задачу и дважды назначаем одного участника.
        var now = DateTime.UtcNow;
        var assigneeId = Guid.NewGuid();
        var task = TaskItem.Create(Guid.NewGuid(), Guid.NewGuid(), "Task", null, TaskPriority.Medium, null, now);
        task.Assign(assigneeId, now);
        task.Assign(assigneeId, now.AddMinutes(1));

        // В агрегате остаётся ровно один факт назначения.
        var assigned = Assert.Single(task.DomainEvents.OfType<TaskAssignedDomainEvent>());
        Assert.Equal(assigneeId, assigned.AssigneeUserId);
    }

    /// <summary>Проверяет отсутствие секретного токена в событии приглашения.</summary>
    [Fact]
    public void Invitation_event_contains_no_token_or_hash()
    {
        // Создаём приглашение с заведомо узнаваемым хешем.
        var now = DateTime.UtcNow;
        var invitation = WorkspaceInvitation.Create(
            Guid.NewGuid(), Guid.NewGuid(), "invite@example.com", new string('S', 64), now.AddDays(1), now);

        // Публичный факт содержит адресата и идентификаторы, но не token/hash свойства.
        var domainEvent = Assert.Single(invitation.DomainEvents.OfType<WorkspaceInvitationCreatedDomainEvent>());
        Assert.Equal("INVITE@EXAMPLE.COM", domainEvent.InvitedEmail);
        Assert.DoesNotContain(domainEvent.GetType().GetProperties(), property =>
            property.Name.Contains("Token", StringComparison.OrdinalIgnoreCase)
            || property.Name.Contains("Hash", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Проверяет обязательность срока и исполнителя для deadline marker.</summary>
    [Fact]
    public void Deadline_marker_requires_due_date_and_assignee()
    {
        // Задача без deadline не может породить ложное уведомление.
        var task = TaskItem.Create(
            Guid.NewGuid(), Guid.NewGuid(), "No deadline", null, TaskPriority.Low, null, DateTime.UtcNow);

        Assert.Throws<DomainException>(() => DeadlineNotification.Create(task, 1440, DateTime.UtcNow));
    }
}
