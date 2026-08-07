using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using StackExchange.Redis;
using TaskApp.Application.Common;
using TaskApp.Application.Tasks;

namespace TaskApp.Infrastructure.Caching;

public sealed class RedisTaskReadCache : ITaskReadCache, IAsyncDisposable
{
    private static readonly Action<ILogger, Exception?> _redisUnavailable = LoggerMessage.Define(
        LogLevel.Warning,
        new EventId(3001, nameof(RedisTaskReadCache)),
        "Redis недоступен; чтение задач продолжено через PostgreSQL.");
    private static readonly JsonSerializerOptions _json = new(JsonSerializerDefaults.Web);
    private static readonly TimeSpan _lifetime = TimeSpan.FromMinutes(2);
    private readonly ConfigurationOptions _options;
    private readonly ILogger<RedisTaskReadCache> _logger;
    private readonly SemaphoreSlim _connectionLock = new(1, 1);
    private ConnectionMultiplexer? _connection;

    public RedisTaskReadCache(string connectionString, ILogger<RedisTaskReadCache> logger)
    {
        _options = ConfigurationOptions.Parse(connectionString);
        _options.AbortOnConnectFail = false;
        _options.ConnectTimeout = 500;
        _options.AsyncTimeout = 500;
        _logger = logger;
    }

    public Task<TaskDto?> GetTaskAsync(Guid workspaceId, Guid taskId, CancellationToken ct) =>
        TryAsync(async database =>
        {
            var version = await VersionAsync(database, workspaceId);
            return Deserialize<TaskDto>(await database.StringGetAsync($"taskapp:tasks:{workspaceId}:{version}:item:{taskId}"));
        }, default(TaskDto));

    public Task SetTaskAsync(Guid workspaceId, TaskDto task, CancellationToken ct) =>
        TryAsync(async database =>
        {
            var version = await VersionAsync(database, workspaceId);
            await database.StringSetAsync(
                $"taskapp:tasks:{workspaceId}:{version}:item:{task.Id}",
                JsonSerializer.Serialize(task, _json),
                _lifetime);
            return true;
        }, false);

    public Task<PagedResult<TaskDto>?> GetSearchAsync(Guid workspaceId, TaskSearch search, CancellationToken ct) =>
        TryAsync(async database =>
        {
            var version = await VersionAsync(database, workspaceId);
            return Deserialize<PagedResult<TaskDto>>(
                await database.StringGetAsync($"taskapp:tasks:{workspaceId}:{version}:search:{SearchHash(search)}"));
        }, default(PagedResult<TaskDto>));

    public Task SetSearchAsync(Guid workspaceId, TaskSearch search, PagedResult<TaskDto> page, CancellationToken ct) =>
        TryAsync(async database =>
        {
            var version = await VersionAsync(database, workspaceId);
            await database.StringSetAsync(
                $"taskapp:tasks:{workspaceId}:{version}:search:{SearchHash(search)}",
                JsonSerializer.Serialize(page, _json),
                _lifetime);
            return true;
        }, false);

    public Task InvalidateWorkspaceAsync(Guid workspaceId, CancellationToken ct) =>
        TryAsync(async database =>
        {
            await database.StringIncrementAsync($"taskapp:tasks:{workspaceId}:version");
            return true;
        }, false);

    public async ValueTask DisposeAsync()
    {
        if (_connection is not null)
        {
            await _connection.DisposeAsync();
        }
        _connectionLock.Dispose();
    }

    private async Task<T?> TryAsync<T>(Func<IDatabase, Task<T?>> action, T? fallback)
    {
        try
        {
            var connection = await ConnectionAsync();
            return await action(connection.GetDatabase());
        }
        catch (Exception exception) when (exception is RedisException or TimeoutException or InvalidOperationException)
        {
            _redisUnavailable(_logger, exception);
            return fallback;
        }
    }

    private async Task<ConnectionMultiplexer> ConnectionAsync()
    {
        if (_connection is { IsConnected: true })
        {
            return _connection;
        }

        await _connectionLock.WaitAsync();
        try
        {
            if (_connection is not { IsConnected: true })
            {
                _connection?.Dispose();
                _connection = await ConnectionMultiplexer.ConnectAsync(_options);
            }
            return _connection;
        }
        finally
        {
            _connectionLock.Release();
        }
    }

    private static async Task<long> VersionAsync(IDatabase database, Guid workspaceId)
    {
        var value = await database.StringGetAsync($"taskapp:tasks:{workspaceId}:version");
        return value.TryParse(out long version) ? version : 0;
    }

    private static T? Deserialize<T>(RedisValue value) =>
        value.IsNullOrEmpty ? default : JsonSerializer.Deserialize<T>((string)value!, _json);

    private static string SearchHash(TaskSearch search) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(search, _json))));
}
