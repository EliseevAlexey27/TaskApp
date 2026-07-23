using System.Security.Cryptography;
using FluentValidation;
using MediatR;
using TaskApp.Application.Common;
using TaskApp.Domain.Users;
using TaskApp.Domain.Workspaces;

namespace TaskApp.Application.Workspaces;

/// <summary>Представляет workspace, доступный текущему пользователю.</summary>
/// <param name="Id">Идентификатор workspace.</param>
/// <param name="Name">Название workspace.</param>
/// <param name="CreatedByUserId">Идентификатор создателя.</param>
/// <param name="Role">Роль текущего пользователя.</param>
/// <param name="CreatedAt">Время создания в UTC.</param>
public sealed record WorkspaceDto(Guid Id, string Name, Guid CreatedByUserId, WorkspaceRole Role, DateTime CreatedAt);

/// <summary>Представляет участие в workspace.</summary>
/// <param name="UserId">Идентификатор пользователя-участника.</param>
/// <param name="Role">Роль в workspace.</param>
/// <param name="JoinedAt">Время вступления в UTC.</param>
public sealed record MemberDto(Guid UserId, WorkspaceRole Role, DateTime JoinedAt);

/// <summary>Создаёт workspace, принадлежащий текущему пользователю.</summary>
/// <param name="Name">Название workspace.</param>
public sealed record CreateWorkspaceCommand(string Name) : IRequest<Result<Guid>>;

/// <summary>Запрашивает все workspace, доступные текущему пользователю.</summary>
public sealed record GetWorkspacesQuery : IRequest<Result<IReadOnlyList<WorkspaceDto>>>;

/// <summary>Запрашивает один workspace, доступный текущему пользователю.</summary>
/// <param name="WorkspaceId">Идентификатор workspace.</param>
public sealed record GetWorkspaceQuery(Guid WorkspaceId) : IRequest<Result<WorkspaceDto>>;

/// <summary>Удаляет workspace, принадлежащий текущему пользователю.</summary>
/// <param name="WorkspaceId">Идентификатор workspace.</param>
public sealed record DeleteWorkspaceCommand(Guid WorkspaceId) : IRequest<Result<bool>>;

/// <summary>Запрашивает участников workspace.</summary>
/// <param name="WorkspaceId">Идентификатор workspace.</param>
public sealed record GetMembersQuery(Guid WorkspaceId) : IRequest<Result<IReadOnlyList<MemberDto>>>;

/// <summary>Изменяет роль участника workspace.</summary>
/// <param name="WorkspaceId">Идентификатор workspace.</param>
/// <param name="UserId">Идентификатор целевого участника.</param>
/// <param name="Role">Запрашиваемая роль.</param>
public sealed record ChangeMemberRoleCommand(Guid WorkspaceId, Guid UserId, WorkspaceRole Role) : IRequest<Result<bool>>;

/// <summary>Удаляет участника workspace, не являющегося владельцем.</summary>
/// <param name="WorkspaceId">Идентификатор workspace.</param>
/// <param name="UserId">Идентификатор целевого участника.</param>
public sealed record RemoveMemberCommand(Guid WorkspaceId, Guid UserId) : IRequest<Result<bool>>;

/// <summary>Создаёт ограниченное по времени приглашение в workspace.</summary>
/// <param name="WorkspaceId">Идентификатор workspace.</param>
/// <param name="Email">Email приглашённого пользователя.</param>
public sealed record CreateInvitationCommand(Guid WorkspaceId, string Email) : IRequest<Result<InvitationCreatedDto>>;

/// <summary>Содержит одноразовый секрет приглашения, возвращаемый после создания.</summary>
/// <param name="Id">Идентификатор приглашения.</param>
/// <param name="Token">Исходный одноразовый токен принятия.</param>
/// <param name="ExpiresAt">Время истечения срока действия в UTC.</param>
public sealed record InvitationCreatedDto(Guid Id, string Token, DateTime ExpiresAt);

/// <summary>Принимает приглашение в workspace для текущего пользователя.</summary>
/// <param name="Token">Исходный токен принятия.</param>
public sealed record AcceptInvitationCommand(string Token) : IRequest<Result<Guid>>;

/// <summary>Проверяет входные данные создания workspace.</summary>
public sealed class CreateWorkspaceValidator : AbstractValidator<CreateWorkspaceCommand>
{
    /// <summary>Инициализирует правила проверки workspace.</summary>
    public CreateWorkspaceValidator() => RuleFor(x => x.Name).NotEmpty().MaximumLength(Workspace.MaxNameLength);
}

/// <summary>Проверяет входные данные приглашения в workspace.</summary>
public sealed class CreateInvitationValidator : AbstractValidator<CreateInvitationCommand>
{
    /// <summary>Инициализирует правила проверки приглашения.</summary>
    public CreateInvitationValidator() => RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(320);
}

/// <summary>Обрабатывает создание workspace и добавление владельца.</summary>
public sealed class CreateWorkspaceHandler(ICurrentUser current, IWorkspaceRepository workspaces, IUnitOfWork uow, IClock clock)
    : IRequestHandler<CreateWorkspaceCommand, Result<Guid>>
{
    /// <inheritdoc />
    public async Task<Result<Guid>> Handle(CreateWorkspaceCommand command, CancellationToken ct)
    {
        if (!current.IsAuthenticated)
        {
            return Errors.Unauthorized<Guid>();
        }

        var workspace = Workspace.Create(command.Name, current.UserId, clock.UtcNow);
        await workspaces.AddAsync(workspace, ct);
        await uow.SaveChangesAsync(ct);
        return Result<Guid>.Success(workspace.Id);
    }
}

/// <summary>Обрабатывает получение workspace, доступных текущему пользователю.</summary>
public sealed class GetWorkspacesHandler(ICurrentUser current, IWorkspaceRepository workspaces)
    : IRequestHandler<GetWorkspacesQuery, Result<IReadOnlyList<WorkspaceDto>>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<WorkspaceDto>>> Handle(GetWorkspacesQuery query, CancellationToken ct)
    {
        if (!current.IsAuthenticated)
        {
            return Errors.Unauthorized<IReadOnlyList<WorkspaceDto>>();
        }

        var items = await workspaces.GetForUserAsync(current.UserId, ct);
        return Result<IReadOnlyList<WorkspaceDto>>.Success(items.Select(x => new WorkspaceDto(x.Id, x.Name, x.CreatedByUserId,
            x.Members.Single(m => m.UserId == current.UserId).Role, x.CreatedAt)).ToArray());
    }
}

/// <summary>Обрабатывает получение workspace в границах tenant.</summary>
public sealed class GetWorkspaceHandler(ICurrentUser current, IWorkspaceRepository workspaces)
    : IRequestHandler<GetWorkspaceQuery, Result<WorkspaceDto>>
{
    /// <inheritdoc />
    public async Task<Result<WorkspaceDto>> Handle(GetWorkspaceQuery query, CancellationToken ct)
    {
        var ws = await workspaces.GetByIdAsync(query.WorkspaceId, ct);
        if (ws is null)
        {
            return Errors.NotFound<WorkspaceDto>("Workspace");
        }

        var member = WorkspaceAccess.Member(ws, current.UserId);
        if (member is null)
        {
            return Errors.NotFound<WorkspaceDto>("Workspace");
        }

        return Result<WorkspaceDto>.Success(new(ws.Id, ws.Name, ws.CreatedByUserId, member.Role, ws.CreatedAt));
    }
}

/// <summary>Обрабатывает удаление workspace только владельцем.</summary>
public sealed class DeleteWorkspaceHandler(ICurrentUser current, IWorkspaceRepository workspaces, IUnitOfWork uow)
    : IRequestHandler<DeleteWorkspaceCommand, Result<bool>>
{
    /// <inheritdoc />
    public async Task<Result<bool>> Handle(DeleteWorkspaceCommand command, CancellationToken ct)
    {
        var ws = await workspaces.GetByIdAsync(command.WorkspaceId, ct);
        if (ws is null)
        {
            return Errors.NotFound<bool>("Workspace");
        }

        var member = WorkspaceAccess.Member(ws, current.UserId);
        if (member is null)
        {
            return Errors.NotFound<bool>("Workspace");
        }

        if (member.Role != WorkspaceRole.Owner)
        {
            return Errors.Forbidden<bool>();
        }

        workspaces.Remove(ws);
        await uow.SaveChangesAsync(ct);
        return Result<bool>.Success(true);
    }
}

/// <summary>Обрабатывает получение участников workspace.</summary>
public sealed class GetMembersHandler(ICurrentUser current, IWorkspaceRepository workspaces)
    : IRequestHandler<GetMembersQuery, Result<IReadOnlyList<MemberDto>>>
{
    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<MemberDto>>> Handle(GetMembersQuery query, CancellationToken ct)
    {
        var ws = await workspaces.GetByIdAsync(query.WorkspaceId, ct);
        if (ws is null)
        {
            return Errors.NotFound<IReadOnlyList<MemberDto>>("Workspace");
        }

        if (WorkspaceAccess.Member(ws, current.UserId) is null)
        {
            return Errors.NotFound<IReadOnlyList<MemberDto>>("Workspace");
        }

        var members = ws.Members
            .Select(member => new MemberDto(member.UserId, member.Role, member.JoinedAt))
            .ToArray();

        return Result<IReadOnlyList<MemberDto>>.Success(members);
    }
}

/// <summary>Обрабатывает изменение роли участника администратором или владельцем.</summary>
public sealed class ChangeMemberRoleHandler(ICurrentUser current, IWorkspaceRepository workspaces, IUnitOfWork uow, IClock clock)
    : IRequestHandler<ChangeMemberRoleCommand, Result<bool>>
{
    /// <inheritdoc />
    public async Task<Result<bool>> Handle(ChangeMemberRoleCommand command, CancellationToken ct)
    {
        var ws = await workspaces.GetByIdAsync(command.WorkspaceId, ct);
        if (ws is null)
        {
            return Errors.NotFound<bool>("Workspace");
        }

        var actor = WorkspaceAccess.Member(ws, current.UserId);
        if (actor is null)
        {
            return Errors.NotFound<bool>("Workspace");
        }

        if (!WorkspaceAccess.CanManageMembers(actor) || command.Role == WorkspaceRole.Owner)
        {
            return Errors.Forbidden<bool>();
        }

        var target = WorkspaceAccess.Member(ws, command.UserId);
        if (target is null)
        {
            return Errors.NotFound<bool>("Member");
        }

        if (target.Role == WorkspaceRole.Owner || actor.Role == WorkspaceRole.Admin && target.Role == WorkspaceRole.Admin)
        {
            return Errors.Forbidden<bool>();
        }

        ws.ChangeMemberRole(command.UserId, command.Role, clock.UtcNow);
        await uow.SaveChangesAsync(ct);
        return Result<bool>.Success(true);
    }
}

/// <summary>Обрабатывает удаление участника администратором или владельцем.</summary>
public sealed class RemoveMemberHandler(ICurrentUser current, IWorkspaceRepository workspaces, IUnitOfWork uow, IClock clock)
    : IRequestHandler<RemoveMemberCommand, Result<bool>>
{
    /// <inheritdoc />
    public async Task<Result<bool>> Handle(RemoveMemberCommand command, CancellationToken ct)
    {
        var ws = await workspaces.GetByIdAsync(command.WorkspaceId, ct);
        if (ws is null)
        {
            return Errors.NotFound<bool>("Workspace");
        }

        var actor = WorkspaceAccess.Member(ws, current.UserId);
        if (actor is null)
        {
            return Errors.NotFound<bool>("Workspace");
        }

        if (!WorkspaceAccess.CanManageMembers(actor))
        {
            return Errors.Forbidden<bool>();
        }

        var target = WorkspaceAccess.Member(ws, command.UserId);
        if (target is null)
        {
            return Errors.NotFound<bool>("Member");
        }

        if (target.Role == WorkspaceRole.Owner || actor.Role == WorkspaceRole.Admin && target.Role == WorkspaceRole.Admin)
        {
            return Errors.Forbidden<bool>();
        }

        ws.RemoveMember(command.UserId, clock.UtcNow);
        await uow.SaveChangesAsync(ct);
        return Result<bool>.Success(true);
    }
}

/// <summary>Обрабатывает создание одноразового приглашения в workspace.</summary>
public sealed class CreateInvitationHandler(ICurrentUser current, IWorkspaceRepository workspaces, IInvitationRepository invitations,
    ITokenService tokens, IUnitOfWork uow, IClock clock) : IRequestHandler<CreateInvitationCommand, Result<InvitationCreatedDto>>
{
    /// <inheritdoc />
    public async Task<Result<InvitationCreatedDto>> Handle(CreateInvitationCommand command, CancellationToken ct)
    {
        var ws = await workspaces.GetByIdAsync(command.WorkspaceId, ct);
        if (ws is null)
        {
            return Errors.NotFound<InvitationCreatedDto>("Workspace");
        }

        var actor = WorkspaceAccess.Member(ws, current.UserId);
        if (actor is null)
        {
            return Errors.NotFound<InvitationCreatedDto>("Workspace");
        }

        if (!WorkspaceAccess.CanManageMembers(actor))
        {
            return Errors.Forbidden<InvitationCreatedDto>();
        }

        var email = User.NormalizeEmail(command.Email);
        if (await invitations.HasPendingAsync(ws.Id, email, clock.UtcNow, ct))
        {
            return Errors.Conflict<InvitationCreatedDto>("invitation.pending_exists", "An active invitation already exists.");
        }

        var raw = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48)).Replace('+', '-').Replace('/', '_').TrimEnd('=');
        var expires = clock.UtcNow.AddDays(7);
        var invitation = WorkspaceInvitation.Create(ws.Id, current.UserId, email, tokens.HashToken(raw), expires, clock.UtcNow);
        await invitations.AddAsync(invitation, ct);
        await uow.SaveChangesAsync(ct);
        return Result<InvitationCreatedDto>.Success(new(invitation.Id, raw, expires));
    }
}

/// <summary>Обрабатывает принятие действующего приглашения приглашённым пользователем.</summary>
public sealed class AcceptInvitationHandler(ICurrentUser current, IUserRepository users, IWorkspaceRepository workspaces,
    IInvitationRepository invitations, ITokenService tokens, IUnitOfWork uow, IClock clock)
    : IRequestHandler<AcceptInvitationCommand, Result<Guid>>
{
    /// <inheritdoc />
    public async Task<Result<Guid>> Handle(AcceptInvitationCommand command, CancellationToken ct)
    {
        if (!current.IsAuthenticated)
        {
            return Errors.Unauthorized<Guid>();
        }

        var invitation = await invitations.GetByTokenHashAsync(tokens.HashToken(command.Token), ct);
        if (invitation is null)
        {
            return Errors.NotFound<Guid>("Invitation");
        }

        var user = await users.GetByIdAsync(current.UserId, ct);
        if (user is null)
        {
            return Errors.Unauthorized<Guid>();
        }

        var ws = await workspaces.GetByIdAsync(invitation.WorkspaceId, ct);
        if (ws is null)
        {
            return Errors.NotFound<Guid>("Workspace");
        }

        invitation.Accept(user.Email, clock.UtcNow);
        ws.AddMember(user.Id, WorkspaceRole.Member, clock.UtcNow);
        await uow.SaveChangesAsync(ct);
        return Result<Guid>.Success(ws.Id);
    }
}
