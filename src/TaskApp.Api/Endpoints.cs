using MediatR;
using TaskApp.Application.Admin;
using TaskApp.Application.Auth;
using TaskApp.Application.Comments;
using TaskApp.Application.Common;
using TaskApp.Application.Tasks;
using TaskApp.Application.Workspaces;
using TaskApp.Domain.Tasks;
using TaskApp.Domain.Workspaces;

namespace TaskApp.Api;

/// <summary>
/// Определяет HTTP-маршруты TaskApp и связывает их с MediatR use cases.
/// </summary>
public static class Endpoints
{
    /// <summary>
    /// Регистрирует все HTTP endpoint'ы TaskApp.
    /// </summary>
    /// <param name="app">Построитель маршрутов приложения.</param>
    /// <returns>Тот же построитель маршрутов для цепочки вызовов.</returns>
    public static IEndpointRouteBuilder MapTaskAppEndpoints(this IEndpointRouteBuilder app)
    {
        MapAuth(app);
        MapWorkspaces(app);
        MapTasks(app);
        MapAdmin(app);

        return app;
    }

    /// <summary>Регистрирует endpoint'ы регистрации, входа и управления токенами.</summary>
    /// <param name="app">Построитель маршрутов приложения.</param>
    private static void MapAuth(IEndpointRouteBuilder app)
    {
        var auth = app.MapGroup("/api/auth").WithTags("Auth");

        auth.MapPost("/register", RegisterAsync).RequireRateLimiting("auth");
        auth.MapPost("/login", LoginAsync).RequireRateLimiting("auth");
        auth.MapPost("/refresh", RefreshAsync);
        auth.MapPost("/revoke", RevokeAsync);
    }

    /// <summary>Регистрирует endpoint'ы workspace, участников и приглашений.</summary>
    /// <param name="app">Построитель маршрутов приложения.</param>
    private static void MapWorkspaces(IEndpointRouteBuilder app)
    {
        var workspaces = app
            .MapGroup("/api/workspaces")
            .WithTags("Workspaces")
            .RequireAuthorization();

        workspaces.MapGet("/", GetWorkspacesAsync);
        workspaces.MapPost("/", CreateWorkspaceAsync);
        workspaces.MapGet("/{workspaceId:guid}", GetWorkspaceAsync);
        workspaces.MapDelete("/{workspaceId:guid}", DeleteWorkspaceAsync);
        workspaces.MapGet("/{workspaceId:guid}/members", GetMembersAsync);
        workspaces.MapPatch("/{workspaceId:guid}/members/{userId:guid}", ChangeMemberRoleAsync);
        workspaces.MapDelete("/{workspaceId:guid}/members/{userId:guid}", RemoveMemberAsync);
        workspaces.MapPost("/{workspaceId:guid}/invitations", CreateInvitationAsync);

        app.MapPost("/api/invitations/{token}/accept", AcceptInvitationAsync)
            .RequireAuthorization()
            .WithTags("Invitations");
    }

    /// <summary>Регистрирует endpoint'ы задач и комментариев.</summary>
    /// <param name="app">Построитель маршрутов приложения.</param>
    private static void MapTasks(IEndpointRouteBuilder app)
    {
        var tasks = app
            .MapGroup("/api/workspaces/{workspaceId:guid}/tasks")
            .WithTags("Tasks")
            .RequireAuthorization();

        tasks.MapGet("/", SearchTasksAsync);
        tasks.MapPost("/", CreateTaskAsync);
        tasks.MapGet("/{taskId:guid}", GetTaskAsync);
        tasks.MapPatch("/{taskId:guid}", UpdateTaskAsync);
        tasks.MapDelete("/{taskId:guid}", DeleteTaskAsync);
        tasks.MapGet("/{taskId:guid}/comments", GetCommentsAsync);
        tasks.MapPost("/{taskId:guid}/comments", AddCommentAsync);
        tasks.MapDelete("/{taskId:guid}/comments/{commentId:guid}", DeleteCommentAsync);
    }

    /// <summary>Регистрирует endpoint глобальной административной статистики.</summary>
    /// <param name="app">Построитель маршрутов приложения.</param>
    private static void MapAdmin(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/admin/statistics", GetStatisticsAsync)
            .RequireAuthorization("SystemAdmin")
            .WithTags("Admin");
    }

    /// <summary>Регистрирует пользователя и возвращает первоначальную пару токенов.</summary>
    /// <param name="request">Email, отображаемое имя и пароль нового пользователя.</param>
    /// <param name="sender">Отправитель MediatR-запросов.</param>
    /// <param name="ct">Токен отмены HTTP-запроса.</param>
    /// <returns>Данные пользователя и выданная пара токенов.</returns>
    [EndpointSummary("Регистрирует пользователя и возвращает первоначальную пару токенов.")]
    private static async Task<IResult> RegisterAsync(
        RegisterRequest request,
        ISender sender,
        CancellationToken ct)
    {
        var command = new RegisterCommand(request.Email, request.DisplayName, request.Password);
        var result = await sender.Send(command, ct);
        return result.ToHttp(Results.Ok);
    }

    /// <summary>Аутентифицирует пользователя по email и паролю.</summary>
    /// <param name="request">Учётные данные пользователя.</param>
    /// <param name="sender">Отправитель MediatR-запросов.</param>
    /// <param name="ct">Токен отмены HTTP-запроса.</param>
    /// <returns>Данные пользователя и новая пара токенов.</returns>
    [EndpointSummary("Аутентифицирует пользователя по email и паролю.")]
    private static async Task<IResult> LoginAsync(
        LoginRequest request,
        ISender sender,
        CancellationToken ct)
    {
        var result = await sender.Send(new LoginCommand(request.Email, request.Password), ct);
        return result.ToHttp();
    }

    /// <summary>Ротирует действующий refresh token.</summary>
    /// <param name="request">Исходный refresh token.</param>
    /// <param name="sender">Отправитель MediatR-запросов.</param>
    /// <param name="ct">Токен отмены HTTP-запроса.</param>
    /// <returns>Новая пара access token и refresh token.</returns>
    [EndpointSummary("Ротирует действующий refresh token.")]
    private static async Task<IResult> RefreshAsync(
        TokenRequest request,
        ISender sender,
        CancellationToken ct)
    {
        var result = await sender.Send(new RefreshCommand(request.RefreshToken), ct);
        return result.ToHttp();
    }

    /// <summary>Идемпотентно отзывает refresh token.</summary>
    /// <param name="request">Исходный refresh token.</param>
    /// <param name="sender">Отправитель MediatR-запросов.</param>
    /// <param name="ct">Токен отмены HTTP-запроса.</param>
    /// <returns>Пустой успешный ответ после отзыва.</returns>
    [EndpointSummary("Идемпотентно отзывает refresh token.")]
    private static async Task<IResult> RevokeAsync(
        TokenRequest request,
        ISender sender,
        CancellationToken ct)
    {
        var result = await sender.Send(new RevokeCommand(request.RefreshToken), ct);
        return result.ToHttp(_ => Results.NoContent());
    }

    /// <summary>Возвращает workspace, доступные текущему пользователю.</summary>
    /// <param name="sender">Отправитель MediatR-запросов.</param>
    /// <param name="ct">Токен отмены HTTP-запроса.</param>
    /// <returns>Список доступных workspace.</returns>
    [EndpointSummary("Возвращает workspace, доступные текущему пользователю.")]
    private static async Task<IResult> GetWorkspacesAsync(ISender sender, CancellationToken ct)
    {
        var result = await sender.Send(new GetWorkspacesQuery(), ct);
        return result.ToHttp();
    }

    /// <summary>Создаёт workspace для текущего пользователя.</summary>
    /// <param name="request">Название нового workspace.</param>
    /// <param name="sender">Отправитель MediatR-запросов.</param>
    /// <param name="ct">Токен отмены HTTP-запроса.</param>
    /// <returns>Идентификатор созданного workspace.</returns>
    [EndpointSummary("Создаёт workspace для текущего пользователя.")]
    private static async Task<IResult> CreateWorkspaceAsync(
        CreateWorkspaceRequest request,
        ISender sender,
        CancellationToken ct)
    {
        var result = await sender.Send(new CreateWorkspaceCommand(request.Name), ct);
        return result.ToHttp(id => Results.Created($"/api/workspaces/{id}", new { id }));
    }

    /// <summary>Возвращает один доступный workspace.</summary>
    /// <param name="workspaceId">Идентификатор workspace.</param>
    /// <param name="sender">Отправитель MediatR-запросов.</param>
    /// <param name="ct">Токен отмены HTTP-запроса.</param>
    /// <returns>Данные workspace с ролью текущего пользователя.</returns>
    [EndpointSummary("Возвращает один доступный workspace.")]
    private static async Task<IResult> GetWorkspaceAsync(
        Guid workspaceId,
        ISender sender,
        CancellationToken ct)
    {
        var result = await sender.Send(new GetWorkspaceQuery(workspaceId), ct);
        return result.ToHttp();
    }

    /// <summary>Удаляет workspace от имени владельца.</summary>
    /// <param name="workspaceId">Идентификатор workspace.</param>
    /// <param name="sender">Отправитель MediatR-запросов.</param>
    /// <param name="ct">Токен отмены HTTP-запроса.</param>
    /// <returns>Пустой успешный ответ после удаления.</returns>
    [EndpointSummary("Удаляет workspace от имени владельца.")]
    private static async Task<IResult> DeleteWorkspaceAsync(
        Guid workspaceId,
        ISender sender,
        CancellationToken ct)
    {
        var result = await sender.Send(new DeleteWorkspaceCommand(workspaceId), ct);
        return result.ToHttp(_ => Results.NoContent());
    }

    /// <summary>Возвращает участников доступного workspace.</summary>
    /// <param name="workspaceId">Идентификатор workspace.</param>
    /// <param name="sender">Отправитель MediatR-запросов.</param>
    /// <param name="ct">Токен отмены HTTP-запроса.</param>
    /// <returns>Список участников и их ролей.</returns>
    [EndpointSummary("Возвращает участников доступного workspace.")]
    private static async Task<IResult> GetMembersAsync(
        Guid workspaceId,
        ISender sender,
        CancellationToken ct)
    {
        var result = await sender.Send(new GetMembersQuery(workspaceId), ct);
        return result.ToHttp();
    }

    /// <summary>Изменяет роль участника workspace.</summary>
    /// <param name="workspaceId">Идентификатор workspace.</param>
    /// <param name="userId">Идентификатор целевого участника.</param>
    /// <param name="request">Новая роль участника.</param>
    /// <param name="sender">Отправитель MediatR-запросов.</param>
    /// <param name="ct">Токен отмены HTTP-запроса.</param>
    /// <returns>Пустой успешный ответ после изменения роли.</returns>
    [EndpointSummary("Изменяет роль участника workspace.")]
    private static async Task<IResult> ChangeMemberRoleAsync(
        Guid workspaceId,
        Guid userId,
        ChangeRoleRequest request,
        ISender sender,
        CancellationToken ct)
    {
        var result = await sender.Send(
            new ChangeMemberRoleCommand(workspaceId, userId, request.Role),
            ct);

        return result.ToHttp(_ => Results.NoContent());
    }

    /// <summary>Удаляет участника из workspace.</summary>
    /// <param name="workspaceId">Идентификатор workspace.</param>
    /// <param name="userId">Идентификатор удаляемого участника.</param>
    /// <param name="sender">Отправитель MediatR-запросов.</param>
    /// <param name="ct">Токен отмены HTTP-запроса.</param>
    /// <returns>Пустой успешный ответ после удаления участника.</returns>
    [EndpointSummary("Удаляет участника из workspace.")]
    private static async Task<IResult> RemoveMemberAsync(
        Guid workspaceId,
        Guid userId,
        ISender sender,
        CancellationToken ct)
    {
        var result = await sender.Send(new RemoveMemberCommand(workspaceId, userId), ct);
        return result.ToHttp(_ => Results.NoContent());
    }

    /// <summary>Создаёт одноразовое приглашение в workspace.</summary>
    /// <param name="workspaceId">Идентификатор workspace.</param>
    /// <param name="request">Email приглашённого пользователя.</param>
    /// <param name="sender">Отправитель MediatR-запросов.</param>
    /// <param name="ct">Токен отмены HTTP-запроса.</param>
    /// <returns>Созданное приглашение с одноразовым секретом.</returns>
    [EndpointSummary("Создаёт одноразовое приглашение в workspace.")]
    private static async Task<IResult> CreateInvitationAsync(
        Guid workspaceId,
        InvitationRequest request,
        ISender sender,
        CancellationToken ct)
    {
        var result = await sender.Send(new CreateInvitationCommand(workspaceId, request.Email), ct);
        return result.ToHttp(invitation =>
            Results.Created($"/api/invitations/{invitation.Id}", invitation));
    }

    /// <summary>Принимает приглашение текущим пользователем.</summary>
    /// <param name="token">Одноразовый токен принятия.</param>
    /// <param name="sender">Отправитель MediatR-запросов.</param>
    /// <param name="ct">Токен отмены HTTP-запроса.</param>
    /// <returns>Идентификатор workspace, в который вступил пользователь.</returns>
    [EndpointSummary("Принимает приглашение текущим пользователем.")]
    private static async Task<IResult> AcceptInvitationAsync(
        string token,
        ISender sender,
        CancellationToken ct)
    {
        var result = await sender.Send(new AcceptInvitationCommand(token), ct);
        return result.ToHttp();
    }

    /// <summary>Возвращает страницу задач workspace с фильтрацией и сортировкой.</summary>
    /// <param name="request">Маршрутные и query-параметры поиска задач.</param>
    /// <param name="sender">Отправитель MediatR-запросов.</param>
    /// <param name="ct">Токен отмены HTTP-запроса.</param>
    /// <returns>Страница подходящих задач.</returns>
    [EndpointSummary("Возвращает страницу задач workspace с фильтрацией и сортировкой.")]
    private static async Task<IResult> SearchTasksAsync(
        [AsParameters] SearchTasksRequest request,
        ISender sender,
        CancellationToken ct)
    {
        var search = new TaskSearch(
            request.Page ?? 1,
            request.PageSize ?? 20,
            request.Search,
            request.Status,
            request.Priority,
            request.AssigneeId,
            request.DueFrom,
            request.DueTo,
            request.Sort ?? "created-desc");

        var result = await sender.Send(new SearchTasksQuery(request.WorkspaceId, search), ct);
        return result.ToHttp();
    }

    /// <summary>Создаёт задачу в workspace.</summary>
    /// <param name="workspaceId">Идентификатор workspace.</param>
    /// <param name="request">Данные новой задачи.</param>
    /// <param name="sender">Отправитель MediatR-запросов.</param>
    /// <param name="ct">Токен отмены HTTP-запроса.</param>
    /// <returns>Идентификатор созданной задачи.</returns>
    [EndpointSummary("Создаёт задачу в workspace.")]
    private static async Task<IResult> CreateTaskAsync(
        Guid workspaceId,
        CreateTaskRequest request,
        ISender sender,
        CancellationToken ct)
    {
        var command = new CreateTaskCommand(
            workspaceId,
            request.Title,
            request.Description,
            request.Priority,
            request.DueAt,
            request.AssigneeId);

        var result = await sender.Send(command, ct);
        return result.ToHttp(id =>
            Results.Created($"/api/workspaces/{workspaceId}/tasks/{id}", new { id }));
    }

    /// <summary>Возвращает одну доступную задачу workspace.</summary>
    /// <param name="workspaceId">Идентификатор workspace.</param>
    /// <param name="taskId">Идентификатор задачи.</param>
    /// <param name="sender">Отправитель MediatR-запросов.</param>
    /// <param name="ct">Токен отмены HTTP-запроса.</param>
    /// <returns>Данные задачи.</returns>
    [EndpointSummary("Возвращает одну доступную задачу workspace.")]
    private static async Task<IResult> GetTaskAsync(
        Guid workspaceId,
        Guid taskId,
        ISender sender,
        CancellationToken ct)
    {
        var result = await sender.Send(new GetTaskQuery(workspaceId, taskId), ct);
        return result.ToHttp();
    }

    /// <summary>Обновляет доступную задачу workspace.</summary>
    /// <param name="workspaceId">Идентификатор workspace.</param>
    /// <param name="taskId">Идентификатор задачи.</param>
    /// <param name="request">Новые данные и статус задачи.</param>
    /// <param name="sender">Отправитель MediatR-запросов.</param>
    /// <param name="ct">Токен отмены HTTP-запроса.</param>
    /// <returns>Пустой успешный ответ после обновления.</returns>
    [EndpointSummary("Обновляет доступную задачу workspace.")]
    private static async Task<IResult> UpdateTaskAsync(
        Guid workspaceId,
        Guid taskId,
        UpdateTaskRequest request,
        ISender sender,
        CancellationToken ct)
    {
        var command = new UpdateTaskCommand(
            workspaceId,
            taskId,
            request.Title,
            request.Description,
            request.Priority,
            request.DueAt,
            request.AssigneeId,
            request.Status);

        var result = await sender.Send(command, ct);
        return result.ToHttp(_ => Results.NoContent());
    }

    /// <summary>Удаляет задачу от имени администратора или владельца workspace.</summary>
    /// <param name="workspaceId">Идентификатор workspace.</param>
    /// <param name="taskId">Идентификатор задачи.</param>
    /// <param name="sender">Отправитель MediatR-запросов.</param>
    /// <param name="ct">Токен отмены HTTP-запроса.</param>
    /// <returns>Пустой успешный ответ после удаления.</returns>
    [EndpointSummary("Удаляет задачу от имени администратора или владельца workspace.")]
    private static async Task<IResult> DeleteTaskAsync(
        Guid workspaceId,
        Guid taskId,
        ISender sender,
        CancellationToken ct)
    {
        var result = await sender.Send(new DeleteTaskCommand(workspaceId, taskId), ct);
        return result.ToHttp(_ => Results.NoContent());
    }

    /// <summary>Возвращает комментарии доступной задачи.</summary>
    /// <param name="workspaceId">Идентификатор workspace.</param>
    /// <param name="taskId">Идентификатор задачи.</param>
    /// <param name="sender">Отправитель MediatR-запросов.</param>
    /// <param name="ct">Токен отмены HTTP-запроса.</param>
    /// <returns>Список комментариев задачи.</returns>
    [EndpointSummary("Возвращает комментарии доступной задачи.")]
    private static async Task<IResult> GetCommentsAsync(
        Guid workspaceId,
        Guid taskId,
        ISender sender,
        CancellationToken ct)
    {
        var result = await sender.Send(new GetCommentsQuery(workspaceId, taskId), ct);
        return result.ToHttp();
    }

    /// <summary>Добавляет комментарий к доступной задаче.</summary>
    /// <param name="workspaceId">Идентификатор workspace.</param>
    /// <param name="taskId">Идентификатор задачи.</param>
    /// <param name="request">Текст нового комментария.</param>
    /// <param name="sender">Отправитель MediatR-запросов.</param>
    /// <param name="ct">Токен отмены HTTP-запроса.</param>
    /// <returns>Идентификатор созданного комментария.</returns>
    [EndpointSummary("Добавляет комментарий к доступной задаче.")]
    private static async Task<IResult> AddCommentAsync(
        Guid workspaceId,
        Guid taskId,
        CommentRequest request,
        ISender sender,
        CancellationToken ct)
    {
        var result = await sender.Send(
            new AddCommentCommand(workspaceId, taskId, request.Body),
            ct);

        return result.ToHttp(id => Results.Created(
            $"/api/workspaces/{workspaceId}/tasks/{taskId}/comments/{id}",
            new { id }));
    }

    /// <summary>Удаляет комментарий при наличии прав автора или администратора.</summary>
    /// <param name="workspaceId">Идентификатор workspace.</param>
    /// <param name="taskId">Идентификатор задачи.</param>
    /// <param name="commentId">Идентификатор комментария.</param>
    /// <param name="sender">Отправитель MediatR-запросов.</param>
    /// <param name="ct">Токен отмены HTTP-запроса.</param>
    /// <returns>Пустой успешный ответ после удаления комментария.</returns>
    [EndpointSummary("Удаляет комментарий при наличии прав автора или администратора.")]
    private static async Task<IResult> DeleteCommentAsync(
        Guid workspaceId,
        Guid taskId,
        Guid commentId,
        ISender sender,
        CancellationToken ct)
    {
        var result = await sender.Send(
            new DeleteCommentCommand(workspaceId, taskId, commentId),
            ct);

        return result.ToHttp(_ => Results.NoContent());
    }

    /// <summary>Возвращает глобальную статистику системному администратору.</summary>
    /// <param name="sender">Отправитель MediatR-запросов.</param>
    /// <param name="ct">Токен отмены HTTP-запроса.</param>
    /// <returns>Количество пользователей, workspace и задач.</returns>
    [EndpointSummary("Возвращает глобальную статистику системному администратору.")]
    private static async Task<IResult> GetStatisticsAsync(ISender sender, CancellationToken ct)
    {
        var result = await sender.Send(new GetStatisticsQuery(), ct);
        return result.ToHttp();
    }
}

/// <summary>Тело HTTP-запроса регистрации пользователя.</summary>
/// <param name="Email">Email нового пользователя.</param>
/// <param name="DisplayName">Публичное отображаемое имя.</param>
/// <param name="Password">Исходный пароль.</param>
public sealed record RegisterRequest(string Email, string DisplayName, string Password);

/// <summary>Тело HTTP-запроса входа.</summary>
/// <param name="Email">Email пользователя.</param>
/// <param name="Password">Исходный пароль.</param>
public sealed record LoginRequest(string Email, string Password);

/// <summary>Тело HTTP-запроса операции с refresh token.</summary>
/// <param name="RefreshToken">Исходный refresh token.</param>
public sealed record TokenRequest(string RefreshToken);

/// <summary>Тело HTTP-запроса создания workspace.</summary>
/// <param name="Name">Название нового workspace.</param>
public sealed record CreateWorkspaceRequest(string Name);

/// <summary>Тело HTTP-запроса изменения роли участника.</summary>
/// <param name="Role">Новая роль в workspace.</param>
public sealed record ChangeRoleRequest(WorkspaceRole Role);

/// <summary>Тело HTTP-запроса создания приглашения.</summary>
/// <param name="Email">Email приглашённого пользователя.</param>
public sealed record InvitationRequest(string Email);

/// <summary>Тело HTTP-запроса создания задачи.</summary>
/// <param name="Title">Название задачи.</param>
/// <param name="Description">Необязательное описание.</param>
/// <param name="Priority">Начальный приоритет.</param>
/// <param name="DueAt">Необязательный срок выполнения в UTC.</param>
/// <param name="AssigneeId">Необязательный идентификатор исполнителя.</param>
public sealed record CreateTaskRequest(
    string Title,
    string? Description,
    TaskPriority Priority,
    DateTime? DueAt,
    Guid? AssigneeId);

/// <summary>Тело HTTP-запроса обновления задачи.</summary>
/// <param name="Title">Новое название задачи.</param>
/// <param name="Description">Новое необязательное описание.</param>
/// <param name="Priority">Новый приоритет.</param>
/// <param name="DueAt">Новый необязательный срок выполнения в UTC.</param>
/// <param name="AssigneeId">Новый необязательный идентификатор исполнителя.</param>
/// <param name="Status">Новый статус задачи.</param>
public sealed record UpdateTaskRequest(
    string Title,
    string? Description,
    TaskPriority Priority,
    DateTime? DueAt,
    Guid? AssigneeId,
    TaskItemStatus Status);

/// <summary>Тело HTTP-запроса создания комментария.</summary>
/// <param name="Body">Текст комментария.</param>
public sealed record CommentRequest(string Body);

/// <summary>Маршрутные и query-параметры поиска задач.</summary>
/// <param name="WorkspaceId">Идентификатор workspace из маршрута.</param>
/// <param name="Page">Необязательный номер страницы.</param>
/// <param name="PageSize">Необязательный размер страницы.</param>
/// <param name="Search">Необязательный текст поиска.</param>
/// <param name="Status">Необязательный фильтр по статусу.</param>
/// <param name="Priority">Необязательный фильтр по приоритету.</param>
/// <param name="AssigneeId">Необязательный фильтр по исполнителю.</param>
/// <param name="DueFrom">Необязательная нижняя граница срока в UTC.</param>
/// <param name="DueTo">Необязательная верхняя граница срока в UTC.</param>
/// <param name="Sort">Необязательное выражение сортировки.</param>
public sealed record SearchTasksRequest(
    Guid WorkspaceId,
    int? Page,
    int? PageSize,
    string? Search,
    TaskItemStatus? Status,
    TaskPriority? Priority,
    Guid? AssigneeId,
    DateTime? DueFrom,
    DateTime? DueTo,
    string? Sort);
