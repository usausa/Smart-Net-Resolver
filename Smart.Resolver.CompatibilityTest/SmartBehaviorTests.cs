namespace Smart.Resolver.CompatibilityTest;

using Microsoft.Extensions.DependencyInjection;

using Smart.Resolver;

public sealed class SmartBehaviorTests : BehaviorTests
{
    protected override IServiceProvider CreateServiceProvider(IServiceCollection services)
    {
        var factory = new SmartServiceProviderFactory();
        var config = factory.CreateBuilder(services);
        return factory.CreateServiceProvider(config);
    }
}
