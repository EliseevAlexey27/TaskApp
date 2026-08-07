using TaskApp.Infrastructure;
using TaskApp.Infrastructure.Operations;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddNotifierInfrastructure(builder.Configuration);
builder.Services.AddTaskAppWorkerHealthChecks(builder.Configuration);
builder.Services.AddTaskAppObservability(builder.Configuration, "TaskApp.Notifier");
builder.Logging.AddTaskAppOpenTelemetryLogging(builder.Configuration);

var app = builder.Build();
app.MapTaskAppHealthChecks();
await app.RunAsync();
