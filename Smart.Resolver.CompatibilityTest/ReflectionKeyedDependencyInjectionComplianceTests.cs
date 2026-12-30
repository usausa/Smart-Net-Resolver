namespace Smart.Resolver.CompatibilityTest;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Specification;

public sealed class ReflectionKeyedDependencyInjectionComplianceTests : KeyedDependencyInjectionSpecificationTests
{
    public override bool SupportsIServiceProviderIsKeyedService => true;

    protected override IServiceProvider CreateServiceProvider(IServiceCollection collection) => ReflectionServiceProvider.Create(collection);
}
