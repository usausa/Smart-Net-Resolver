namespace Smart.Resolver.CompatibilityTest;

using Microsoft.Extensions.DependencyInjection;

public sealed class DefaultBehaviorTests : BehaviorTests
{
    protected override IServiceProvider CreateServiceProvider(IServiceCollection services) => services.BuildServiceProvider();
}
