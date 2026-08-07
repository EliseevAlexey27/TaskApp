using System.Security.Cryptography;
using System.Text;
using Hangfire.Dashboard;

namespace TaskApp.Api;

internal sealed class HangfireDashboardOptions
{
    public const string SectionName = "HangfireDashboard";
    public bool Enabled { get; set; }
    public string Path { get; set; } = "/hangfire";
    public string? Username { get; set; }
    public string? Password { get; set; }
}

internal sealed class HangfireBasicAuthenticationFilter(string username, string password)
    : IDashboardAuthorizationFilter
{
    private readonly byte[] _expectedUsername = SHA256.HashData(Encoding.UTF8.GetBytes(username));
    private readonly byte[] _expectedPassword = SHA256.HashData(Encoding.UTF8.GetBytes(password));

    public bool Authorize(DashboardContext context)
    {
        var http = context.GetHttpContext();
        var authorization = http.Request.Headers.Authorization.ToString();
        if (TryReadCredentials(authorization, out var suppliedUsername, out var suppliedPassword)
            && CryptographicOperations.FixedTimeEquals(
                _expectedUsername,
                SHA256.HashData(Encoding.UTF8.GetBytes(suppliedUsername)))
            && CryptographicOperations.FixedTimeEquals(
                _expectedPassword,
                SHA256.HashData(Encoding.UTF8.GetBytes(suppliedPassword))))
        {
            return true;
        }

        http.Response.StatusCode = StatusCodes.Status401Unauthorized;
        http.Response.Headers.WWWAuthenticate = "Basic realm=\"TaskApp Hangfire\", charset=\"UTF-8\"";
        return false;
    }

    private static bool TryReadCredentials(
        string authorization,
        out string username,
        out string password)
    {
        username = string.Empty;
        password = string.Empty;
        if (!authorization.StartsWith("Basic ", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        try
        {
            var decoded = Encoding.UTF8.GetString(Convert.FromBase64String(authorization[6..].Trim()));
            var separator = decoded.IndexOf(':', StringComparison.Ordinal);
            if (separator <= 0)
            {
                return false;
            }

            username = decoded[..separator];
            password = decoded[(separator + 1)..];
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
