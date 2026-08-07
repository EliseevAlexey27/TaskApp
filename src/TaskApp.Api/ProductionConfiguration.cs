using System.Net;

namespace TaskApp.Api;

internal static class ApiProductionConfiguration
{
    public static void Validate(IConfiguration configuration, IHostEnvironment environment)
    {
        if (!environment.IsProduction())
        {
            return;
        }

        if (configuration.GetValue<bool>("Database:MigrateOnStartup"))
        {
            throw new InvalidOperationException(
                "Database:MigrateOnStartup должен быть отключён в Production; используйте отдельный migrator release step.");
        }

        var signingKey = configuration["Jwt:SigningKey"];
        if (string.IsNullOrWhiteSpace(signingKey)
            || signingKey.StartsWith("DEVELOPMENT-ONLY", StringComparison.OrdinalIgnoreCase)
            || signingKey.StartsWith("replace-with", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("В Production обязателен отдельный Jwt:SigningKey.");
        }

        var allowedHosts = configuration["AllowedHosts"];
        if (string.IsNullOrWhiteSpace(allowedHosts) || allowedHosts == "*")
        {
            throw new InvalidOperationException("В Production AllowedHosts должен содержать домен TaskApp.");
        }

        if (!IPAddress.TryParse(configuration["ReverseProxy:KnownProxy"], out _))
        {
            throw new InvalidOperationException(
                "В Production ReverseProxy:KnownProxy должен содержать IP доверенного reverse proxy.");
        }
    }
}
