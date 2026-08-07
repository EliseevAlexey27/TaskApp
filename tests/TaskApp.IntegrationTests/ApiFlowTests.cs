using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using TaskApp.Infrastructure.Persistence;
using Testcontainers.PostgreSql;

namespace TaskApp.IntegrationTests;

/// <summary>
/// Проверяет API целиком: HTTP pipeline, Application, EF Core и настоящую PostgreSQL в Docker.
/// </summary>
public sealed class ApiFlowTests : IAsyncLifetime
{
    // Для каждого экземпляра тестового класса создаётся изолированный контейнер PostgreSQL.
    private readonly PostgreSqlContainer _database = new PostgreSqlBuilder("postgres:18.4")
        .WithDatabase("taskapp_tests")
        .WithUsername("postgres")
        .WithPassword("postgres")
        .Build();
    private WebApplicationFactory<Program> _factory = null!;

    /// <summary>Запускает PostgreSQL, создаёт тестовый HTTP host и применяет миграции.</summary>
    public async Task InitializeAsync()
    {
        await _database.StartAsync();

        // WebApplicationFactory запускает настоящий Program.cs в памяти без внешнего веб-сервера.
        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            // Development включает endpoint OpenAPI, который проверяется отдельным тестом.
            builder.UseEnvironment("Development");
            builder.ConfigureLogging(logging => logging.ClearProviders());

            // Подменяем строку подключения адресом временного PostgreSQL-контейнера.
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:Database"] = _database.GetConnectionString(),
                ["RabbitMq:PublisherEnabled"] = "false",
                ["HangfireDashboard:Enabled"] = "true",
                ["HangfireDashboard:Username"] = "dashboard-user",
                ["HangfireDashboard:Password"] = "dashboard-password"
            }));

            // Удаляем исходную регистрацию DbContext и подключаем его к тестовой БД.
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<DbContextOptions<AppDbContext>>();
                services.RemoveAll<AppDbContext>();
                services.AddDbContext<AppDbContext>(options => options.UseNpgsql(_database.GetConnectionString()));
            });
        });

        // Создаём схему тестовой БД теми же миграциями, которые использует приложение.
        using var scope = _factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<AppDbContext>().Database.MigrateAsync();
    }

    /// <summary>
    /// Проверяет основной пользовательский поток, tenant isolation и одноразовость refresh-токена.
    /// </summary>
    [Fact]
    public async Task Auth_task_comment_refresh_and_tenant_isolation_flow_works()
    {
        // Владелец регистрируется, создаёт workspace, задачу и комментарий.
        using var owner = Client();
        var ownerAuth = await Register(owner, "owner@example.com", "Owner");
        owner.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", ownerAuth.AccessToken);
        var workspaceId = await PostForId(owner, "/api/workspaces", new
        {
            name = "Owner team"
        });
        var taskId = await PostForId(owner, $"/api/workspaces/{workspaceId}/tasks", new
        {
            title = "First task",
            description = "Integration",
            priority = 2,
            dueAt = (DateTime?)null,
            assigneeId = ownerAuth.UserId
        });
        var commentId = await PostForId(owner, $"/api/workspaces/{workspaceId}/tasks/{taskId}/comments", new
        {
            body = "Looks good"
        });
        Assert.NotEqual(Guid.Empty, commentId);

        // Пользователь из другого tenant не должен увидеть задачу владельца.
        using var outsider = Client();
        var outsiderAuth = await Register(outsider, "outsider@example.com", "Outsider");
        outsider.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", outsiderAuth.AccessToken);
        var hidden = await outsider.GetAsync($"/api/workspaces/{workspaceId}/tasks/{taskId}");
        Assert.Equal(HttpStatusCode.NotFound, hidden.StatusCode);

        // Первый refresh ротирует токен, а повторное использование старого токена запрещено.
        var rotated = await owner.PostAsJsonAsync("/api/auth/refresh", new
        {
            refreshToken = ownerAuth.RefreshToken
        });
        Assert.Equal(HttpStatusCode.OK, rotated.StatusCode);
        var replay = await owner.PostAsJsonAsync("/api/auth/refresh", new
        {
            refreshToken = ownerAuth.RefreshToken
        });
        Assert.Equal(HttpStatusCode.Unauthorized, replay.StatusCode);
    }

    /// <summary>Проверяет защиту авторизованного endpoint от анонимного запроса.</summary>
    [Fact]
    public async Task Protected_endpoint_rejects_anonymous_request()
    {
        using var client = Client();
        var response = await client.GetAsync("/api/workspaces");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    /// <summary>Проверяет раздельные liveness/readiness endpoints и фактическую проверку PostgreSQL.</summary>
    [Fact]
    public async Task Health_endpoints_report_process_and_dependency_state()
    {
        using var client = Client();

        var live = await client.GetAsync("/health/live");
        Assert.Equal(HttpStatusCode.OK, live.StatusCode);
        using var liveJson = JsonDocument.Parse(await live.Content.ReadAsStringAsync());
        Assert.Equal("healthy", liveJson.RootElement.GetProperty("status").GetString());
        Assert.True(liveJson.RootElement.GetProperty("checks").TryGetProperty("self", out _));

        var ready = await client.GetAsync("/health/ready");
        var readyBody = await ready.Content.ReadAsStringAsync();
        Assert.True(ready.StatusCode == HttpStatusCode.OK, readyBody);
        using var readyJson = JsonDocument.Parse(readyBody);
        var checks = readyJson.RootElement.GetProperty("checks");
        Assert.Equal(
            "healthy",
            checks.GetProperty("postgresql").GetProperty("status").GetString());
    }

    /// <summary>Проверяет, что Hangfire Dashboard отклоняет анонимный доступ и принимает Basic Auth.</summary>
    [Fact]
    public async Task Hangfire_dashboard_requires_valid_basic_authentication()
    {
        Assert.True(_factory.Services.GetRequiredService<IConfiguration>()
            .GetValue<bool>("HangfireDashboard:Enabled"));

        // Отключаем redirect, чтобы явно проверить challenge защищённого dashboard.
        using var client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });

        var anonymous = await client.GetAsync("/hangfire/");
        Assert.Equal(HttpStatusCode.Unauthorized, anonymous.StatusCode);
        Assert.Equal("Basic", anonymous.Headers.WwwAuthenticate.Single().Scheme);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes("dashboard-user:wrong-password")));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/hangfire/")).StatusCode);

        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes("dashboard-user:dashboard-password")));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/hangfire/")).StatusCode);
    }

    /// <summary>Проверяет перенос русского описания endpoint в OpenAPI-документ.</summary>
    [Fact]
    public async Task OpenApi_document_contains_endpoint_xml_summary()
    {
        using var client = Client();
        var response = await client.GetAsync("/openapi/v1.json");
        response.EnsureSuccessStatusCode();

        var json = await response.Content.ReadAsStringAsync();
        using var document = JsonDocument.Parse(json);
        Assert.True(document.RootElement.TryGetProperty("paths", out var paths), json);
        Assert.True(paths.TryGetProperty("/api/auth/register", out var registerPath), json);
        Assert.True(registerPath.TryGetProperty("post", out var operation), json);
        Assert.True(operation.TryGetProperty("summary", out var summaryElement), json);

        var summary = summaryElement.GetString();

        Assert.Equal("Регистрирует пользователя и возвращает первоначальную пару токенов.", summary);
    }

    // Создаёт отдельный HTTP-клиент, работающий с тестовым host по HTTPS-адресу.
    private HttpClient Client() => _factory.CreateClient(new WebApplicationFactoryClientOptions
    {
        BaseAddress = new Uri("https://localhost")
    });

    // Регистрирует пользователя и преобразует JSON-ответ в данные авторизации.
    private static async Task<AuthData> Register(HttpClient client, string email, string name)
    {
        var response = await client.PostAsJsonAsync("/api/auth/register", new
        {
            email,
            displayName = name,
            password = "VeryStrong!123"
        });
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<AuthData>())!;
    }

    // Отправляет POST и извлекает Guid из стандартного ответа { "id": "..." }.
    private static async Task<Guid> PostForId(HttpClient client, string url, object body)
    {
        var response = await client.PostAsJsonAsync(url, body);
        response.EnsureSuccessStatusCode();
        using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        return json.RootElement.GetProperty("id").GetGuid();
    }

    /// <summary>Освобождает тестовый HTTP host и удаляет PostgreSQL-контейнер.</summary>
    public async Task DisposeAsync()
    {
        _factory.Dispose();
        await _database.DisposeAsync();
    }

    private sealed record AuthData(Guid UserId, string AccessToken, string RefreshToken);
}
