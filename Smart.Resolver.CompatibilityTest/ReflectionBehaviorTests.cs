namespace Smart.Resolver.CompatibilityTest;

using Microsoft.Extensions.DependencyInjection;

public sealed class ReflectionBehaviorTests : BehaviorTests
{
    protected override IServiceProvider CreateServiceProvider(IServiceCollection services) => ReflectionServiceProvider.Create(services);
}
