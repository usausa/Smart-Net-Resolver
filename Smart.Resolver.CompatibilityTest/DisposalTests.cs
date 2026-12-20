namespace Smart.Resolver.CompatibilityTest;

using Microsoft.Extensions.DependencyInjection;

using Smart.Resolver;

public sealed class DisposalTests
{
    [Fact]
    public void ScopedServiceIsNotResolvedFromDisposedScope()
    {
        var services = new ServiceCollection();
        services.AddScoped<ScopedService>();
        var provider = CreateServiceProvider(services);

        var scope1 = provider.CreateScope();
        var service1 = scope1.ServiceProvider.GetRequiredService<ScopedService>();
        scope1.Dispose();
        using var scope2 = provider.CreateScope();
        var service2 = scope2.ServiceProvider.GetRequiredService<ScopedService>();

        Assert.Throws<ObjectDisposedException>(scope1.ServiceProvider.GetRequiredService<ScopedService>);
        Assert.NotSame(service1, service2);
        Assert.Same(service2, scope2.ServiceProvider.GetRequiredService<ScopedService>());
    }

    [Fact]
    public void ServiceIsNotResolvedFromDisposedProvider()
    {
        var services = new ServiceCollection();
        services.AddSingleton<SingletonService>();
        services.AddTransient<TransientService>();
        var provider = CreateServiceProvider(services);
        provider.GetRequiredService<SingletonService>();
        provider.GetRequiredService<TransientService>();
        ((IDisposable)provider).Dispose();

        Assert.Throws<ObjectDisposedException>(provider.GetRequiredService<SingletonService>);
        Assert.Throws<ObjectDisposedException>(provider.GetRequiredService<TransientService>);
    }

    [Fact]
    public void ScopedServicesAreDisposedInReverseCreationOrder()
    {
        var services = new ServiceCollection();
        services.AddSingleton<DisposeOrder>();
        services.AddScoped<OrderedDependency>();
        services.AddScoped<OrderedConsumer>();
        var provider = CreateServiceProvider(services);
        var order = provider.GetRequiredService<DisposeOrder>();

        var scope = provider.CreateScope();
        var consumer = scope.ServiceProvider.GetRequiredService<OrderedConsumer>();
        scope.Dispose();

        Assert.Equal([consumer, consumer.Dependency], order.Disposed);
    }

    [Fact]
    public void SingletonServicesAreDisposedInReverseCreationOrder()
    {
        var services = new ServiceCollection();
        services.AddSingleton<DisposeOrder>();
        services.AddSingleton<OrderedDependency>();
        services.AddSingleton<OrderedConsumer>();
        var provider = CreateServiceProvider(services);
        var order = provider.GetRequiredService<DisposeOrder>();
        var consumer = provider.GetRequiredService<OrderedConsumer>();
        ((IDisposable)provider).Dispose();

        Assert.Equal([consumer, consumer.Dependency], order.Disposed);
    }

    [Fact]
    public void SingletonServicesAreDisposedInReverseCreationOrderWithoutDisposalTracking()
    {
        var services = new ServiceCollection();
        services.AddSingleton<DisposeOrder>();
        services.AddSingleton<OrderedDependency>();
        services.AddSingleton<OrderedConsumer>();
        var provider = CreateServiceProvider(services, new SmartServiceProviderOption { DisposalTracking = false });
        var order = provider.GetRequiredService<DisposeOrder>();
        var consumer = provider.GetRequiredService<OrderedConsumer>();
        ((IDisposable)provider).Dispose();

        Assert.Equal([consumer, consumer.Dependency], order.Disposed);
    }

    [Fact]
    public void InstanceIsNotDisposed()
    {
        using var instance = new DisposableService();
        var services = new ServiceCollection();
        services.AddSingleton(instance);
        var provider = CreateServiceProvider(services);
        provider.GetRequiredService<DisposableService>();
        ((IDisposable)provider).Dispose();

        Assert.False(instance.Disposed);
    }

    [Fact]
    public void KeyedInstanceIsNotDisposed()
    {
        using var instance = new DisposableService();
        var services = new ServiceCollection();
        services.AddKeyedSingleton("key", instance);
        var provider = CreateServiceProvider(services);
        provider.GetRequiredKeyedService<DisposableService>("key");
        ((IDisposable)provider).Dispose();

        Assert.False(instance.Disposed);
    }

    [Fact]
    public void EnumerableOfInstancesIsSame()
    {
        var services = new ServiceCollection();
        services.AddSingleton(new MultipleService());
        services.AddSingleton(new MultipleService());
        var provider = CreateServiceProvider(services);

        var first = provider.GetRequiredService<IEnumerable<MultipleService>>();
        var second = provider.GetRequiredService<IEnumerable<MultipleService>>();

        Assert.Same(first, second);
    }

    [Fact]
    public void KeyedEnumerableOfInstancesIsSame()
    {
        var services = new ServiceCollection();
        services.AddKeyedSingleton("key", new MultipleService());
        services.AddKeyedSingleton("key", new MultipleService());
        var provider = CreateServiceProvider(services);

        var first = provider.GetKeyedServices<MultipleService>("key");
        var second = provider.GetKeyedServices<MultipleService>("key");

        Assert.Same(first, second);
    }

    private static IServiceProvider CreateServiceProvider(IServiceCollection services) =>
        CreateServiceProvider(services, new SmartServiceProviderOption());

    private static IServiceProvider CreateServiceProvider(IServiceCollection services, SmartServiceProviderOption option)
    {
        var factory = new SmartServiceProviderFactory { Option = option };
        var config = factory.CreateBuilder(services);
        return factory.CreateServiceProvider(config);
    }

    public sealed class ScopedService;

    public sealed class SingletonService;

    public sealed class TransientService;

    public sealed class MultipleService;

    public sealed class DisposableService : IDisposable
    {
        public bool Disposed { get; private set; }

        public void Dispose()
        {
            Disposed = true;
        }
    }

    public sealed class DisposeOrder
    {
        private readonly List<object> disposed = [];

        public IReadOnlyList<object> Disposed => disposed;

        public void Add(object instance)
        {
            disposed.Add(instance);
        }
    }

    public sealed class OrderedDependency : IDisposable
    {
        private readonly DisposeOrder order;

        public OrderedDependency(DisposeOrder order)
        {
            this.order = order;
        }

        public void Dispose()
        {
            order.Add(this);
        }
    }

    public sealed class OrderedConsumer : IDisposable
    {
        private readonly DisposeOrder order;

        public OrderedDependency Dependency { get; }

        public OrderedConsumer(DisposeOrder order, OrderedDependency dependency)
        {
            this.order = order;
            Dependency = dependency;
        }

        public void Dispose()
        {
            order.Add(this);
        }
    }
}
