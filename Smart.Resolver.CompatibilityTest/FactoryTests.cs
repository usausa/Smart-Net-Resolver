namespace Smart.Resolver.CompatibilityTest;

using Microsoft.Extensions.DependencyInjection;

using Smart.Resolver;

public sealed class FactoryTests
{
    [Fact]
    public void FactoryCreatesIndependentProviders()
    {
        var factory = new SmartServiceProviderFactory();
        using var provider1 = (IDisposable)CreateServiceProvider(factory);
        using var provider2 = (IDisposable)CreateServiceProvider(factory);

        Assert.Single(((IServiceProvider)provider1).GetServices<Service>());
        Assert.Single(((IServiceProvider)provider2).GetServices<Service>());
        Assert.Single(((IServiceProvider)provider2).GetServices<GenericService<int>>());
    }

    [Fact]
    public void ActionIsAppliedToEachProvider()
    {
        var count = 0;
        var factory = new SmartServiceProviderFactory(config =>
        {
            count++;
            config.Bind<ConfiguredService>().ToSelf().InSingletonScope();
        });
        using var provider1 = (IDisposable)CreateServiceProvider(factory);
        using var provider2 = (IDisposable)CreateServiceProvider(factory);

        var service1 = Assert.Single(((IServiceProvider)provider1).GetServices<ConfiguredService>());
        var service2 = Assert.Single(((IServiceProvider)provider2).GetServices<ConfiguredService>());
        Assert.NotSame(service1, service2);
        Assert.Equal(2, count);
    }

    [Fact]
    public void ServicesAreNotDuplicatedWhenBindingIsAlreadyUsed()
    {
        using var provider1 = (IDisposable)CreateServiceProvider(new SmartServiceProviderFactory(static config => config.UseOpenGenericBinding().UseArrayBinding()));
        using var provider2 = (IDisposable)CreateServiceProvider(new SmartServiceProviderFactory(new ResolverConfig().UseOpenGenericBinding().UseArrayBinding()));

        Assert.Single(((IServiceProvider)provider1).GetServices<GenericService<int>>());
        Assert.Single(((IServiceProvider)provider1).GetServices<IEnumerable<Service>>());
        Assert.Single(((IServiceProvider)provider2).GetServices<GenericService<int>>());
        Assert.Single(((IServiceProvider)provider2).GetServices<IEnumerable<Service>>());
    }

    [Fact]
    public void ScopedServiceIsNotSharedWithoutRootScope()
    {
        var factory = new SmartServiceProviderFactory { Option = new SmartServiceProviderOption { RootScope = false } };
        using var provider = (IDisposable)CreateServiceProvider(factory);

        Assert.NotSame(((IServiceProvider)provider).GetService<Service>(), ((IServiceProvider)provider).GetService<Service>());
    }

    [Fact]
    public void ProviderIsCreatedFromOtherConfig()
    {
        var config = new ResolverConfig();
        config.Bind<Service>().ToSelf().InSingletonScope();
        using var provider = (IDisposable)new SmartServiceProviderFactory().CreateServiceProvider(config);

        Assert.NotNull(((IServiceProvider)provider).GetService<Service>());
    }

    private static IServiceProvider CreateServiceProvider(SmartServiceProviderFactory factory)
    {
        var services = new ServiceCollection();
        services.AddScoped<Service>();
        services.AddTransient(typeof(GenericService<>));
        var config = factory.CreateBuilder(services);
        return factory.CreateServiceProvider(config);
    }

    public sealed class Service;

    public sealed class ConfiguredService;

    public sealed class GenericService<T>
    {
        public T? Value { get; init; }
    }
}
