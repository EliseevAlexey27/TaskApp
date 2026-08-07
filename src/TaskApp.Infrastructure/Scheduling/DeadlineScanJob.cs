using Hangfire;
using TaskApp.Application.Common;

namespace TaskApp.Infrastructure.Scheduling;

public sealed class DeadlineScanJob(IDeadlineNotificationService service, IClock clock)
{
    [DisableConcurrentExecution(timeoutInSeconds: 1800)]
    [AutomaticRetry(Attempts = 2)]
    public Task<int> RunAsync() =>
        service.CreateApproachingEventsAsync(clock.UtcNow, TimeSpan.FromHours(24), CancellationToken.None);
}
