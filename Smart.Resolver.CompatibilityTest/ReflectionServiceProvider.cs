namespace Smart.Resolver.CompatibilityTest;

using Microsoft.Extensions.DependencyInjection;

using Smart.Resolver;
using Smart.Resolver.Builders;

internal static class ReflectionServiceProvider
{
    public static IServiceProvider Create(IServiceCollection services)
    {
        var factory = new SmartServiceProviderFactory(static config =>
        {
            config.Components.RemoveAll<IFactoryBuilder>();
            config.UseFactoryBuilder<ReflectionFactoryBuilder>();
        });
        var config = factory.CreateBuilder(services);
        return factory.CreateServiceProvider(config);
    }
}
