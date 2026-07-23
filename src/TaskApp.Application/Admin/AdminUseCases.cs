using MediatR;
using TaskApp.Application.Common;

namespace TaskApp.Application.Admin;

/// <summary>
/// Содержит глобальные агрегированные показатели для системных администраторов.
/// </summary>
/// <param name="Users">Общее количество зарегистрированных пользователей.</param>
/// <param name="Workspaces">Общее количество workspace.</param>
/// <param name="Tasks">Общее количество задач.</param>
public sealed record StatisticsDto(int Users, int Workspaces, int Tasks);

/// <summary>
/// Запрашивает глобальную статистику TaskApp для системного администратора.
/// </summary>
public sealed record GetStatisticsQuery : IRequest<Result<StatisticsDto>>;

/// <summary>
/// Обрабатывает запросы глобальной статистики.
/// </summary>
public sealed class GetStatisticsHandler(IUserRepository users, IWorkspaceRepository workspaces, ITaskRepository tasks)
    : IRequestHandler<GetStatisticsQuery, Result<StatisticsDto>>
{
    /// <inheritdoc />
    public async Task<Result<StatisticsDto>> Handle(GetStatisticsQuery query, CancellationToken ct) =>
        Result<StatisticsDto>.Success(new(await users.CountAsync(ct), await workspaces.CountAsync(ct), await tasks.CountAsync(ct)));
}
