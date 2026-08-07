using Microsoft.EntityFrameworkCore;
using TaskApp.Application.Common;
using TaskApp.Domain.Tasks;
using TaskApp.Infrastructure.Persistence;

namespace TaskApp.Infrastructure.Scheduling;

public sealed class DeadlineNotificationService(AppDbContext db, ITaskRepository tasks) : IDeadlineNotificationService
{
    public async Task<int> CreateApproachingEventsAsync(DateTime now, TimeSpan window, CancellationToken ct)
    {
        var windowMinutes = checked((int)window.TotalMinutes);
        var candidates = await tasks.GetDeadlinesAsync(now, now.Add(window), ct);
        if (candidates.Count == 0)
        {
            return 0;
        }

        var taskIds = candidates.Select(task => task.Id).ToArray();
        var existing = await db.DeadlineNotifications
            .Where(marker => taskIds.Contains(marker.TaskId) && marker.WindowMinutes == windowMinutes)
            .Select(marker => new { marker.TaskId, marker.DueAt })
            .ToListAsync(ct);
        var keys = existing.Select(x => (x.TaskId, Ticks: x.DueAt.Ticks / 10)).ToHashSet();
        var markers = candidates
            .Where(task => task.DueAt is { } dueAt && !keys.Contains((task.Id, dueAt.Ticks / 10)))
            .Select(task => DeadlineNotification.Create(task, windowMinutes, now))
            .ToArray();
        if (markers.Length == 0)
        {
            return 0;
        }

        db.DeadlineNotifications.AddRange(markers);
        await db.SaveChangesAsync(ct);
        return markers.Length;
    }
}
