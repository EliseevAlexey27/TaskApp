namespace TaskApp.ArchitectureTests;

/// <summary>
/// Проверяет направление зависимостей между проектами Clean Architecture.
/// </summary>
public sealed class DependencyTests
{
    /// <summary>Проверяет полную независимость Domain от остальных проектов TaskApp.</summary>
    [Fact]
    public void Domain_has_no_project_dependencies()
    {
        // Читаем реальные ссылки скомпилированной Domain-сборки.
        var references = typeof(Domain.Users.User).Assembly.GetReferencedAssemblies().Select(x => x.Name).ToArray();

        // Внутренний слой не должен ссылаться на слои, расположенные снаружи.
        Assert.DoesNotContain("TaskApp.Application", references);
        Assert.DoesNotContain("TaskApp.Infrastructure", references);
        Assert.DoesNotContain("TaskApp.Api", references);
    }

    /// <summary>Проверяет отсутствие зависимостей Application от Infrastructure и Api.</summary>
    [Fact]
    public void Application_does_not_depend_on_outer_layers()
    {
        // Application может зависеть от Domain, но не от технических внешних слоёв.
        var references = typeof(Application.DependencyInjection).Assembly.GetReferencedAssemblies().Select(x => x.Name).ToArray();

        Assert.DoesNotContain("TaskApp.Infrastructure", references);
        Assert.DoesNotContain("TaskApp.Api", references);
    }

    /// <summary>Проверяет, что фоновые hosts не ссылаются на HTTP API.</summary>
    [Fact]
    public void Background_hosts_do_not_depend_on_api()
    {
        // Hosts являются composition roots и могут ссылаться на Application/Infrastructure, но не на Api.
        var notifier = System.Reflection.Assembly.Load("TaskApp.Notifier").GetReferencedAssemblies();
        var scheduler = System.Reflection.Assembly.Load("TaskApp.Scheduler").GetReferencedAssemblies();

        Assert.DoesNotContain(notifier, reference => reference.Name == "TaskApp.Api");
        Assert.DoesNotContain(scheduler, reference => reference.Name == "TaskApp.Api");
    }

    /// <summary>Проверяет использование MassTransit вместо прямой зависимости production-кода от RabbitMQ.Client.</summary>
    [Fact]
    public void Infrastructure_uses_masstransit_as_message_transport()
    {
        // Транспортный слой должен программироваться через MassTransit publishers/consumers.
        var references = typeof(Infrastructure.DependencyInjection).Assembly
            .GetReferencedAssemblies()
            .Select(reference => reference.Name)
            .ToArray();

        Assert.Contains("MassTransit", references);
        Assert.DoesNotContain("RabbitMQ.Client", references);
    }
}
