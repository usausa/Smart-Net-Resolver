namespace Smart.Resolver.CompatibilityTest;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

public abstract class BehaviorTests
{
    protected abstract IServiceProvider CreateServiceProvider(IServiceCollection services);

    //--------------------------------------------------------------------------------
    // FromKeyedServices
    //--------------------------------------------------------------------------------

    [Theory]
    [InlineData("a", "none", "a")]
    [InlineData(null, "none", "none")]
    public void KeyedParameterIsResolvedByLookupMode(string? key, string expectedNullKey, string expectedInheritKey)
    {
        var services = new ServiceCollection();
        services.AddSingleton(new NamedService("none"));
        services.AddKeyedSingleton("a", new NamedService("a"));
        services.AddTransient<LookupConsumer>();
        services.AddKeyedTransient<LookupConsumer>("a");
        using var provider = (IDisposable)CreateServiceProvider(services);

        var consumer = ((IServiceProvider)provider).GetRequiredKeyedService<LookupConsumer>(key);

        Assert.Equal(expectedNullKey, consumer.NullKey.Name);
        Assert.Equal(expectedInheritKey, consumer.InheritKey.Name);
    }

    //--------------------------------------------------------------------------------
    // ServiceKey
    //--------------------------------------------------------------------------------

    [Fact]
    public void AnyKeyEnumerationPassesRegisteredKeys()
    {
        var services = new ServiceCollection();
        services.AddKeyedTransient<KeyService>("a");
        services.AddKeyedTransient<KeyService>("b");
        using var provider = (IDisposable)CreateServiceProvider(services);

        var instances = ((IServiceProvider)provider).GetKeyedServices<KeyService>(KeyedService.AnyKey);

        Assert.Equal(["a", "b"], instances.Select(static x => x.Key));
    }

    [Fact]
    public void AnyKeyEnumerationSharesSingletonWithRegisteredKey()
    {
        var services = new ServiceCollection();
        services.AddKeyedSingleton<KeyService>("a");
        using var provider = (IDisposable)CreateServiceProvider(services);

        var instances = ((IServiceProvider)provider).GetKeyedServices<KeyService>(KeyedService.AnyKey).ToArray();
        var instance = ((IServiceProvider)provider).GetRequiredKeyedService<KeyService>("a");

        Assert.Same(instance, Assert.Single(instances));
        Assert.Equal("a", instance.Key);
    }

    [Fact]
    public void AnyKeyEnumerationInheritsRegisteredKeys()
    {
        var services = new ServiceCollection();
        services.AddKeyedSingleton("a", new NamedService("a"));
        services.AddKeyedSingleton("b", new NamedService("b"));
        services.AddKeyedTransient<InheritConsumer>("a");
        services.AddKeyedTransient<InheritConsumer>("b");
        using var provider = (IDisposable)CreateServiceProvider(services);

        var instances = ((IServiceProvider)provider).GetKeyedServices<InheritConsumer>(KeyedService.AnyKey);

        Assert.Equal(["a", "b"], instances.Select(static x => x.Service.Name));
    }

    [Fact]
    public void ServiceKeyOfDifferentTypeThrowsException()
    {
        var services = new ServiceCollection();
        services.AddKeyedTransient<AlternativeKeyService>("a");
        services.AddKeyedTransient<ComparableKeyService>("a");
        services.AddKeyedTransient<NullableKeyService>(1);
        using var provider = (IDisposable)CreateServiceProvider(services);

        Assert.Throws<InvalidOperationException>(() => ((IServiceProvider)provider).GetKeyedService<AlternativeKeyService>("a"));
        Assert.Throws<InvalidOperationException>(() => ((IServiceProvider)provider).GetKeyedService<ComparableKeyService>("a"));
        Assert.Throws<InvalidOperationException>(() => ((IServiceProvider)provider).GetKeyedService<NullableKeyService>(1));
    }

    [Fact]
    public void ServiceKeyOfObjectAcceptsAnyKeyType()
    {
        var services = new ServiceCollection();
        services.AddKeyedTransient<ObjectKeyService>(1);
        services.AddKeyedTransient<ObjectKeyService>("a");
        using var provider = (IDisposable)CreateServiceProvider(services);

        Assert.Equal(1, ((IServiceProvider)provider).GetRequiredKeyedService<ObjectKeyService>(1).Key);
        Assert.Equal("a", ((IServiceProvider)provider).GetRequiredKeyedService<ObjectKeyService>("a").Key);
    }

    [Fact]
    public void ServiceKeyWithoutKeyIsUnresolved()
    {
        var services = new ServiceCollection();
        services.AddTransient<KeyService>();
        services.AddTransient<DefaultKeyService>();
        using var provider = (IDisposable)CreateServiceProvider(services);

        Assert.Throws<InvalidOperationException>(((IServiceProvider)provider).GetService<KeyService>);
        Assert.Equal("default", ((IServiceProvider)provider).GetRequiredService<DefaultKeyService>().Key);
    }

    [Fact]
    public void ServiceKeyWithoutKeyIsResolvedFromRegistration()
    {
        var services = new ServiceCollection();
        services.AddSingleton("registered");
        services.AddTransient<KeyService>();
        services.AddKeyedTransient<KeyService>("a");
        using var provider = (IDisposable)CreateServiceProvider(services);

        Assert.Equal("registered", ((IServiceProvider)provider).GetRequiredService<KeyService>().Key);
        Assert.Equal("a", ((IServiceProvider)provider).GetRequiredKeyedService<KeyService>("a").Key);
    }

    //--------------------------------------------------------------------------------
    // Priority
    //--------------------------------------------------------------------------------

    [Fact]
    public void ExactKeyIsSelectedOverAnyKey()
    {
        var services = new ServiceCollection();
        services.AddKeyedSingleton(KeyedService.AnyKey, new NamedService("any1"));
        services.AddKeyedSingleton("a", new NamedService("a"));
        services.AddKeyedSingleton(KeyedService.AnyKey, new NamedService("any2"));
        using var provider = (IDisposable)CreateServiceProvider(services);

        Assert.Equal("a", ((IServiceProvider)provider).GetRequiredKeyedService<NamedService>("a").Name);
        Assert.Equal("any2", ((IServiceProvider)provider).GetRequiredKeyedService<NamedService>("b").Name);
    }

    [Fact]
    public void ExactKeyIsSelectedOverAnyKeyInOpenGenerics()
    {
        var services = new ServiceCollection();
        services.AddKeyedTransient(typeof(IRepository<>), "a", typeof(Repository<>));
        services.AddKeyedTransient(typeof(IRepository<>), KeyedService.AnyKey, typeof(OtherRepository<>));
        using var provider = (IDisposable)CreateServiceProvider(services);

        Assert.IsType<Repository<string>>(((IServiceProvider)provider).GetRequiredKeyedService<IRepository<string>>("a"));
        Assert.IsType<OtherRepository<string>>(((IServiceProvider)provider).GetRequiredKeyedService<IRepository<string>>("b"));
    }

    [Fact]
    public void ClosedAnyKeyIsSelectedOverOpenGenericExactKey()
    {
        var services = new ServiceCollection();
        services.AddKeyedTransient<IRepository<string>, OtherRepository<string>>(KeyedService.AnyKey);
        services.AddKeyedTransient(typeof(IRepository<>), "a", typeof(Repository<>));
        using var provider = (IDisposable)CreateServiceProvider(services);

        Assert.IsType<OtherRepository<string>>(((IServiceProvider)provider).GetRequiredKeyedService<IRepository<string>>("a"));
    }

    //--------------------------------------------------------------------------------
    // Open generic constraint
    //--------------------------------------------------------------------------------

    [Theory]
    [InlineData(ServiceLifetime.Transient)]
    [InlineData(ServiceLifetime.Scoped)]
    [InlineData(ServiceLifetime.Singleton)]
    public void LastOpenGenericViolatingConstraintThrowsException(ServiceLifetime lifetime)
    {
        var services = new ServiceCollection
        {
            new ServiceDescriptor(typeof(IRepository<>), typeof(Repository<>), lifetime),
            new ServiceDescriptor(typeof(IRepository<>), typeof(StructRepository<>), lifetime)
        };
        using var provider = (IDisposable)CreateServiceProvider(services);
        using var scope = ((IServiceProvider)provider).CreateScope();

        Assert.Throws<ArgumentException>(scope.ServiceProvider.GetService<IRepository<string>>);
        Assert.Throws<ArgumentException>(scope.ServiceProvider.GetService<IRepository<string>>);
        Assert.IsType<StructRepository<int>>(scope.ServiceProvider.GetService<IRepository<int>>());
    }

    [Fact]
    public void OpenGenericViolatingConstraintIsSkippedInEnumeration()
    {
        var services = new ServiceCollection();
        services.AddTransient(typeof(IRepository<>), typeof(Repository<>));
        services.AddTransient(typeof(IRepository<>), typeof(StructRepository<>));
        services.AddKeyedTransient(typeof(IRepository<>), "a", typeof(StructRepository<>));
        using var provider = (IDisposable)CreateServiceProvider(services);

        Assert.IsType<Repository<string>>(Assert.Single(((IServiceProvider)provider).GetServices<IRepository<string>>()));
        Assert.Empty(((IServiceProvider)provider).GetKeyedServices<IRepository<string>>("a"));
        Assert.Throws<ArgumentException>(() => ((IServiceProvider)provider).GetKeyedService<IRepository<string>>("a"));
    }

    [Fact]
    public void ClosedServiceIsSelectedOverOpenGenericViolatingConstraint()
    {
        var services = new ServiceCollection();
        services.AddTransient<IRepository<string>, Repository<string>>();
        services.AddTransient(typeof(IRepository<>), typeof(StructRepository<>));
        using var provider = (IDisposable)CreateServiceProvider(services);

        Assert.IsType<Repository<string>>(((IServiceProvider)provider).GetService<IRepository<string>>());
    }

    [Fact]
    public void OpenGenericViolatingConstraintIsService()
    {
        var services = new ServiceCollection();
        services.AddTransient(typeof(IRepository<>), typeof(StructRepository<>));
        using var provider = (IDisposable)CreateServiceProvider(services);

        Assert.True(((IServiceProvider)provider).GetRequiredService<IServiceProviderIsService>().IsService(typeof(IRepository<string>)));
    }

    //--------------------------------------------------------------------------------
    // Null instance
    //--------------------------------------------------------------------------------

    [Fact]
    public void ScopedFactoryReturningNullIsCalledOncePerScope()
    {
        var count = 0;
        var services = new ServiceCollection();
        services.AddScoped<NamedService>(_ =>
        {
            count++;
            return null!;
        });
        using var provider = (IDisposable)CreateServiceProvider(services);

        for (var i = 1; i <= 2; i++)
        {
            using var scope = ((IServiceProvider)provider).CreateScope();
            Assert.Null(scope.ServiceProvider.GetService<NamedService>());
            Assert.Null(scope.ServiceProvider.GetService<NamedService>());
            Assert.Equal(i, count);
        }
    }

    //--------------------------------------------------------------------------------
    // Root scope
    //--------------------------------------------------------------------------------

    [Fact]
    public void ScopedServiceOfSingletonIsSharedWithRootProvider()
    {
        var services = new ServiceCollection();
        services.AddScoped<DisposableService>();
        services.AddSingleton<SingletonConsumer>();
        services.AddSingleton<SingletonProviderHolder>();
        var provider = CreateServiceProvider(services);

        SingletonConsumer consumer;
        using (var scope = provider.CreateScope())
        {
            consumer = scope.ServiceProvider.GetRequiredService<SingletonConsumer>();
        }

        var holder = provider.GetRequiredService<SingletonProviderHolder>();

        Assert.False(consumer.Service.Disposed);
        Assert.Same(consumer.Service, provider.GetRequiredService<DisposableService>());
        Assert.Same(consumer.Service, holder.Provider.GetRequiredService<DisposableService>());

        ((IDisposable)provider).Dispose();

        Assert.True(consumer.Service.Disposed);
    }

    [Fact]
    public void TransientServiceFromProviderOfSingletonIsDisposedWithRootProvider()
    {
        var services = new ServiceCollection();
        services.AddTransient<DisposableService>();
        services.AddSingleton<SingletonProviderHolder>();
        var provider = CreateServiceProvider(services);
        var service = provider.GetRequiredService<SingletonProviderHolder>().Provider.GetRequiredService<DisposableService>();
        ((IDisposable)provider).Dispose();

        Assert.True(service.Disposed);
    }

    [Fact]
    public void RootProviderDisposesServicesInReverseCreationOrder()
    {
        var order = new List<string>();
        var services = new ServiceCollection();
        services.AddKeyedTransient("transient", (_, _) => new OrderedService("transient", order));
        services.AddKeyedScoped("scoped", (_, _) => new OrderedService("scoped", order));
        services.AddKeyedSingleton("singleton", (_, _) => new OrderedService("singleton", order));
        var provider = CreateServiceProvider(services);
        provider.GetRequiredKeyedService<OrderedService>("scoped");
        provider.GetRequiredKeyedService<OrderedService>("transient");
        provider.GetRequiredKeyedService<OrderedService>("singleton");
        provider.GetRequiredKeyedService<OrderedService>("transient");
        provider.GetRequiredKeyedService<OrderedService>("scoped");
        ((IDisposable)provider).Dispose();

        Assert.Equal(["transient", "singleton", "transient", "scoped"], order);
    }

    [Fact]
    public void ProviderOfSingletonIsNotUsedAfterRootProviderDisposed()
    {
        var services = new ServiceCollection();
        services.AddScoped<DisposableService>();
        services.AddSingleton<SingletonProviderHolder>();
        var provider = CreateServiceProvider(services);
        var holder = provider.GetRequiredService<SingletonProviderHolder>();
        holder.Provider.GetRequiredService<DisposableService>();
        ((IDisposable)provider).Dispose();

        Assert.Throws<ObjectDisposedException>(holder.Provider.GetService<DisposableService>);
    }

    [Fact]
    public async Task RootScopedServiceAndSingletonAreCreatedConcurrently()
    {
        var entered = new TaskCompletionSource();
        var released = new TaskCompletionSource();
        var services = new ServiceCollection();
        services.AddScoped<DisposableService>();
        services.AddSingleton<SingletonConsumer>();
        services.AddTransient<TransientService>();
        services.AddScoped(sp =>
        {
            entered.SetResult();
            SpinWait.SpinUntil(() => released.Task.IsCompleted, TimeSpan.FromSeconds(30));
            sp.GetRequiredService<TransientService>();
            return new NamedService("scoped");
        });
        var provider = CreateServiceProvider(services);

        var scoped = Task.Run(provider.GetRequiredService<NamedService>);
        await entered.Task.WaitAsync(TimeSpan.FromSeconds(30));
        var singleton = Task.Run(provider.GetRequiredService<SingletonConsumer>);
        await Task.Delay(200);
        released.SetResult();

        await Task.WhenAll(scoped, singleton).WaitAsync(TimeSpan.FromSeconds(30));
        ((IDisposable)provider).Dispose();
    }

    [Fact]
    public void RootProviderDisposesServiceWaitingForOtherThread()
    {
        var services = new ServiceCollection();
        services.AddTransient<TransientService>();
        services.AddSingleton<WaitingService>();
        var provider = CreateServiceProvider(services);
        var service = provider.GetRequiredService<WaitingService>();
        ((IDisposable)provider).Dispose();

        Assert.True(service.Completed);
    }

    //--------------------------------------------------------------------------------
    // Types
    //--------------------------------------------------------------------------------

    public sealed class NamedService
    {
        public string Name { get; }

        public NamedService(string name)
        {
            Name = name;
        }
    }

    public sealed class LookupConsumer
    {
        public NamedService NullKey { get; }

        public NamedService InheritKey { get; }

        public LookupConsumer([FromKeyedServices(null)] NamedService nullKey, [FromKeyedServices] NamedService inheritKey)
        {
            NullKey = nullKey;
            InheritKey = inheritKey;
        }
    }

    public sealed class InheritConsumer
    {
        public NamedService Service { get; }

        public InheritConsumer([FromKeyedServices] NamedService service)
        {
            Service = service;
        }
    }

    public sealed class KeyService
    {
        public string Key { get; }

        public KeyService([ServiceKey] string key)
        {
            Key = key;
        }
    }

    public sealed class DefaultKeyService
    {
        public string Key { get; }

        public DefaultKeyService([ServiceKey] string key = "default")
        {
            Key = key;
        }
    }

    public sealed class ObjectKeyService
    {
        public object Key { get; }

        public ObjectKeyService([ServiceKey] object key)
        {
            Key = key;
        }
    }

    public sealed class AlternativeKeyService
    {
        public int Key { get; }

        public AlternativeKeyService()
        {
        }

        public AlternativeKeyService([ServiceKey] int key)
        {
            Key = key;
        }
    }

    public sealed class ComparableKeyService
    {
        public IComparable Key { get; }

        public ComparableKeyService([ServiceKey] IComparable key)
        {
            Key = key;
        }
    }

    public sealed class NullableKeyService
    {
        public int? Key { get; }

        public NullableKeyService([ServiceKey] int? key)
        {
            Key = key;
        }
    }

    public interface IRepository<out T>
    {
        T? Value { get; }
    }

    public sealed class Repository<T> : IRepository<T>
    {
        public T? Value => default;
    }

    public sealed class OtherRepository<T> : IRepository<T>
    {
        public T? Value => default;
    }

    public sealed class StructRepository<T> : IRepository<T>
        where T : struct
    {
        public T Value => default;
    }

    public sealed class TransientService;

    public sealed class DisposableService : IDisposable
    {
        public bool Disposed { get; private set; }

        public void Dispose()
        {
            Disposed = true;
        }
    }

    public sealed class SingletonConsumer
    {
        public DisposableService Service { get; }

        public SingletonConsumer(DisposableService service)
        {
            Service = service;
        }
    }

    public sealed class SingletonProviderHolder
    {
        public IServiceProvider Provider { get; }

        public SingletonProviderHolder(IServiceProvider provider)
        {
            Provider = provider;
        }
    }

    public sealed class OrderedService : IDisposable
    {
        private readonly string name;

        private readonly ICollection<string> order;

        public OrderedService(string name, ICollection<string> order)
        {
            this.name = name;
            this.order = order;
        }

        public void Dispose()
        {
            order.Add(name);
        }
    }

    public sealed class WaitingService : IDisposable
    {
        private readonly IServiceProvider provider;

        public bool Completed { get; private set; }

        public WaitingService(IServiceProvider provider)
        {
            this.provider = provider;
        }

        public void Dispose()
        {
            var thread = new Thread(() =>
            {
                try
                {
                    provider.GetService<TransientService>();
                }
                catch (ObjectDisposedException)
                {
                }
            });
            thread.Start();
            Completed = thread.Join(TimeSpan.FromSeconds(10));
        }
    }
}
