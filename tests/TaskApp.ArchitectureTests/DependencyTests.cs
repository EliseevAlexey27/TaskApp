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
}
