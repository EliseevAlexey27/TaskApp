using TaskApp.Domain.Common;
using TaskApp.Domain.Tasks;
using TaskApp.Domain.Users;
using TaskApp.Domain.Workspaces;

namespace TaskApp.UnitTests;

/// <summary>
/// Проверяет инварианты доменных сущностей без участия Application, БД и HTTP API.
/// </summary>
public sealed class DomainTests
{
    // Фиксированное время делает результаты тестов воспроизводимыми.
    private static readonly DateTime _now = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

    /// <summary>Проверяет автоматическое назначение создателю workspace роли владельца.</summary>
    [Fact]
    public void Workspace_creation_adds_creator_as_owner()
    {
        // Подготовка и действие.
        var owner = Guid.NewGuid();
        var workspace = Workspace.Create("Team", owner, _now);

        // Проверка состояния созданного агрегата.
        var member = Assert.Single(workspace.Members);
        Assert.Equal(owner, member.UserId);
        Assert.Equal(WorkspaceRole.Owner, member.Role);
    }

    /// <summary>Проверяет запрет удаления владельца workspace без передачи владения.</summary>
    [Fact]
    public void Workspace_owner_cannot_be_removed()
    {
        var owner = Guid.NewGuid();
        var workspace = Workspace.Create("Team", owner, _now);

        Assert.Throws<DomainException>(() => workspace.RemoveMember(owner, _now));
    }

    /// <summary>Проверяет обязательность непустого названия задачи.</summary>
    [Fact]
    public void Task_requires_a_title()
    {
        Assert.Throws<ArgumentException>(() => TaskItem.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            " ",
            description: null,
            TaskPriority.Medium,
            dueAt: null,
            _now));
    }

    /// <summary>Проверяет запрет повторного открытия отменённой задачи.</summary>
    [Fact]
    public void Cancelled_task_cannot_be_reopened()
    {
        var task = TaskItem.Create(Guid.NewGuid(), Guid.NewGuid(), "Test", null, TaskPriority.Medium, null, _now);
        task.ChangeStatus(TaskItemStatus.Cancelled, _now);

        Assert.Throws<DomainException>(() => task.ChangeStatus(TaskItemStatus.Todo, _now));
    }

    /// <summary>Проверяет запрет принятия приглашения после истечения его срока.</summary>
    [Fact]
    public void Invitation_cannot_be_accepted_after_expiration()
    {
        var invitation = WorkspaceInvitation.Create(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "user@example.com",
            "hash",
            _now.AddHours(1),
            _now);

        Assert.Throws<DomainException>(() => invitation.Accept("user@example.com", _now.AddHours(2)));
    }

    /// <summary>Проверяет нормализацию email: удаление пробелов и приведение к верхнему регистру.</summary>
    [Fact]
    public void Email_is_normalized() => Assert.Equal("USER@EXAMPLE.COM", User.NormalizeEmail(" User@Example.com "));

    /// <summary>Проверяет запрет повторного добавления существующего участника workspace.</summary>
    [Fact]
    public void Existing_member_cannot_be_added_twice()
    {
        var owner = Guid.NewGuid();
        var workspace = Workspace.Create("Team", owner, _now);

        Assert.Throws<DomainException>(() => workspace.AddMember(owner, WorkspaceRole.Member, _now));
    }
}
