using Hangfire;
using TaskApp.Infrastructure;
using TaskApp.Infrastructure.Scheduling;

var builder = Host.CreateApplicationBuilder(args);
builder.Services.AddSchedulerInfrastructure(builder.Configuration);
using var host = builder.Build();

var recurringJobs = host.Services.GetRequiredService<IRecurringJobManager>();
recurringJobs.AddOrUpdate<DeadlineScanJob>(
    "taskapp-deadline-scan",
    job => job.RunAsync(),
    "*/30 * * * *",
    new RecurringJobOptions { TimeZone = TimeZoneInfo.Utc });

await host.RunAsync();
