using System.Net;
using System.Threading.RateLimiting;
using Hangfire;
using Microsoft.AspNetCore.HttpOverrides;
using TaskApp.Api;
using TaskApp.Application;
using TaskApp.Application.Common;
using TaskApp.Infrastructure;
using TaskApp.Infrastructure.Operations;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddOpenApi();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, CurrentUser>();
builder.Services.AddApplication();
builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddHangfireDashboardInfrastructure(builder.Configuration);
builder.Services.AddTaskAppApiHealthChecks(builder.Configuration);
builder.Services.AddTaskAppObservability(builder.Configuration, "TaskApp.Api");
builder.Logging.AddTaskAppOpenTelemetryLogging(builder.Configuration);
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    var knownProxy = builder.Configuration["ReverseProxy:KnownProxy"];
    if (IPAddress.TryParse(knownProxy, out var address))
    {
        options.KnownProxies.Add(address);
    }
});
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("auth", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
});

var app = builder.Build();
ApiProductionConfiguration.Validate(app.Configuration, app.Environment);
var hangfireDashboard = app.Configuration
    .GetSection(HangfireDashboardOptions.SectionName)
    .Get<HangfireDashboardOptions>() ?? new HangfireDashboardOptions();
if (hangfireDashboard.Enabled)
{
    if (string.IsNullOrWhiteSpace(hangfireDashboard.Username)
        || string.IsNullOrWhiteSpace(hangfireDashboard.Password))
    {
        throw new InvalidOperationException(
            "Для включённого Hangfire Dashboard обязательны HangfireDashboard:Username и HangfireDashboard:Password.");
    }

    if (hangfireDashboard.Path.Length == 0 || hangfireDashboard.Path[0] != '/')
    {
        throw new InvalidOperationException("HangfireDashboard:Path должен начинаться с '/'.");
    }
}

if (app.Configuration.GetValue<bool>("Database:MigrateOnStartup"))
{
    await app.Services.MigrateDatabaseAsync();
}

app.UseForwardedHeaders();
app.UseExceptionHandler();
if (app.Environment.IsDevelopment() || app.Configuration.GetValue<bool>("OpenApi:Enabled"))
{
    app.MapOpenApi();
}

app.UseHttpsRedirection();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
if (hangfireDashboard.Enabled)
{
    app.UseHangfireDashboard(
        hangfireDashboard.Path,
        new DashboardOptions
        {
            Authorization =
            [
                new HangfireBasicAuthenticationFilter(
                    hangfireDashboard.Username!,
                    hangfireDashboard.Password!)
            ]
        });
}

app.MapTaskAppHealthChecks();
app.MapTaskAppEndpoints();
app.Run();

/// <summary>
/// Точка входа HTTP host TaskApp, открытая для integration tests.
/// </summary>
public partial class Program;
