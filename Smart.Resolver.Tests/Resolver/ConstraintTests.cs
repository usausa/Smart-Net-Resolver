namespace Smart.Resolver;

using Smart.Resolver.Attributes;
using Smart.Resolver.Bindings;
using Smart.Resolver.Constraints;
using Smart.Resolver.Mocks;
using Smart.Resolver.Providers;

#pragma warning disable CA2263
public sealed class ConstraintTests
{
    [Fact]
    public void ObjectIsSelectedByNameConstraint()
    {
        var config = new ResolverConfig();
        config.Bind<SimpleObject>().ToSelf().InSingletonScope().Keyed("foo");
        config.Bind<SimpleObject>().ToSelf().InSingletonScope().Keyed("bar");
        config.Bind<KeyedConstraintInjectedObject>().ToSelf();

        using var resolver = config.ToResolver();
        var obj = resolver.Get<KeyedConstraintInjectedObject>();
        var foo = resolver.Get<SimpleObject>("foo");
        var bar = resolver.Get<SimpleObject>("bar");

        Assert.Same(obj.SimpleObject, foo);
        Assert.NotSame(obj.SimpleObject, bar);
    }

    public sealed class KeyedConstraintInjectedObject
    {
        public SimpleObject SimpleObject { get; }

        public KeyedConstraintInjectedObject([ResolveBy("foo")] SimpleObject simpleObject)
        {
            SimpleObject = simpleObject;
        }
    }

    [Fact]
    public void ObjectsIsSelectedByNameConstraint()
    {
        var config = new ResolverConfig();
        config.Bind<IService>().To<Service1>().InSingletonScope().Keyed("foo");
        config.Bind<IService>().To<Service2>().InSingletonScope().Keyed("foo");
        config.Bind<KeyedConstraintArrayInjectedObject>().ToSelf();

        using var resolver = config.ToResolver();
        var obj = resolver.Get<KeyedConstraintArrayInjectedObject>();
        var services = resolver.GetAll<IService>("foo").ToList();

        Assert.Equal(2, obj.Services.Length);
        Assert.True(obj.Services.All(services.Contains));
    }

#pragma warning disable CA1819
    public sealed class KeyedConstraintArrayInjectedObject
    {
        public IService[] Services { get; }

        public KeyedConstraintArrayInjectedObject([ResolveBy("foo")] IService[] services)
        {
            Services = services;
        }
    }
#pragma warning restore CA1819

    [Fact]
    public void ObjectIsInjectedByNameConstraint()
    {
        var config = new ResolverConfig();
        config.UsePropertyInjector();
        config.Bind<SimpleObject>().ToSelf().InSingletonScope().Keyed("foo");
        config.Bind<SimpleObject>().ToSelf().InSingletonScope().Keyed("bar");
        config.Bind<KeyedConstraintPropertyObject>().ToSelf();

        using var resolver = config.ToResolver();
        var obj = resolver.Get<KeyedConstraintPropertyObject>();
        var foo = resolver.Get<SimpleObject>("foo");
        var bar = resolver.Get<SimpleObject>("bar");

        Assert.Same(obj.Injected, foo);
        Assert.NotSame(obj.Injected, bar);
    }

    public sealed class KeyedConstraintPropertyObject
    {
        [Inject]
        [ResolveBy("foo")]
        public SimpleObject? Injected { get; set; }
    }

    [Fact]
    public void ObjectIsSelectedByHasMetadataConstraint()
    {
        var config = new ResolverConfig();
        config.Bind<SimpleObject>().ToSelf().InSingletonScope();
        config.Bind<SimpleObject>().ToSelf().InSingletonScope().Constraint(new HasMetadataConstraint()).WithMetadata("hoge", null);
        config.Bind<HasMetadataConstraintInjectedObject>().ToSelf();

        using var resolver = config.ToResolver();
        var obj = resolver.Get<HasMetadataConstraintInjectedObject>();
        var hoge = resolver.Get(typeof(SimpleObject), "hoge");

        Assert.Same(obj.SimpleObject, hoge);
    }

    [Fact]
    public void KeyResolvedByConstraintIsPassedToProvider()
    {
        var config = new ResolverConfig();
        config.Bind<KeyObject>().ToProvider(static _ => new KeyProvider()).Constraint(new UpperKeyConstraint());
        config.Bind<KeyObject>().ToProvider(static _ => new KeyProvider()).Keyed("bar");

        using var resolver = config.ToResolver();

        Assert.Equal("FOO", resolver.Get<KeyObject>("foo").Key);
        Assert.Equal("bar", resolver.Get<KeyObject>("bar").Key);
    }

    public sealed class UpperKeyConstraint : IConstraint
    {
        public bool Match(BindingMetadata metadata, object? key) => key is "foo";

        public object? ResolveKey(object? key) => ((string?)key)?.ToUpperInvariant();
    }

    public sealed class KeyProvider : IProvider
    {
        public Type TargetType => typeof(KeyObject);

        public DisposalTracking DisposalTracking => DisposalTracking.Never;

        public Func<IResolver, object> CreateFactory(IKernel kernel, Binding binding, object? key) => _ => new KeyObject(key);
    }

    public sealed class KeyObject
    {
        public object? Key { get; }

        public KeyObject(object? key)
        {
            Key = key;
        }
    }

    public sealed class HasMetadataConstraint : IConstraint
    {
        public bool Match(BindingMetadata metadata, object? key) => (key is string str) && metadata.Has(str);
    }

    public sealed class HasMetadataConstraintInjectedObject
    {
        public SimpleObject SimpleObject { get; }

        public HasMetadataConstraintInjectedObject([ResolveBy("hoge")] SimpleObject simpleObject)
        {
            SimpleObject = simpleObject;
        }
    }
}
