namespace Smart.Resolver.CompatibilityTest;

using Microsoft.Extensions.DependencyInjection;

using Smart.Resolver;

public sealed class ScopeTests
{
    [Fact]
    public void ScopedServiceFromFactoryIsCreatedOnceWhenProviderGrowsSlot()
    {
        var services = new ServiceCollection();
        services.AddScoped(static _ => new FactoryService());
        services.AddScoped<ScopedService>();
        for (var i = 0; i < 16; i++)
        {
            services.AddScoped<PaddingService>();
        }

        var provider = CreateServiceProvider(services);
        using var scope = provider.CreateScope();
        scope.ServiceProvider.GetRequiredService<ScopedService>();
        var service1 = scope.ServiceProvider.GetRequiredService<FactoryService>();
        var service2 = scope.ServiceProvider.GetRequiredService<FactoryService>();

        Assert.Same(service1, service2);
    }

    private static IServiceProvider CreateServiceProvider(IServiceCollection services)
    {
        var factory = new SmartServiceProviderFactory();
        var config = factory.CreateBuilder(services);
        return factory.CreateServiceProvider(config);
    }

    public sealed class FactoryService;

    public sealed class ScopedService;

    public sealed class PaddingService;
}
