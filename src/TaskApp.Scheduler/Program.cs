using Hangfire;
using TaskApp.Infrastructure;
using TaskApp.Infrastructure.Operations;
using TaskApp.Infrastructure.Scheduling;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSchedulerInfrastructure(builder.Configuration);
builder.Services.AddTaskAppWorkerHealthChecks(builder.Configuration);
builder.Services.AddTaskAppObservability(builder.Configuration, "TaskApp.Scheduler");
builder.Logging.AddTaskAppOpenTelemetryLogging(builder.Configuration);
var app = builder.Build();

var recurringJobs = app.Services.GetRequiredService<IRecurringJobManager>();
recurringJobs.AddOrUpdate<DeadlineScanJob>(
    "taskapp-deadline-scan",
    job => job.RunAsync(),
    "*/30 * * * *",
    new RecurringJobOptions { TimeZone = TimeZoneInfo.Utc });

app.MapTaskAppHealthChecks();
await app.RunAsync();
