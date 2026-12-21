namespace Smart.Resolver;

using Smart.ComponentModel;
using Smart.Resolver.Scopes;

public sealed class DisposalTrackingTests
{
    [Fact]
    public void TransientDisposedInReverseOrderOnResolverDispose()
    {
        var config = new ResolverConfig();
        config.UseOption(new ResolverOption { DisposalTracking = true });
        config.Bind<DisposeCallback>().ToSelf().InSingletonScope();
        config.Bind<TrackedObject>().ToSelf().InTransientScope();

        var resolver = config.ToResolver();
        var callback = resolver.Get<DisposeCallback>();
        var obj1 = resolver.Get<TrackedObject>();
        var obj2 = resolver.Get<TrackedObject>();

        resolver.Dispose();

        Assert.Equal([obj2, obj1], callback.Disposed);
    }

    [Fact]
    public void SingletonAndTransientDisposedInReverseCreationOrder()
    {
        var config = new ResolverConfig();
        config.UseOption(new ResolverOption { DisposalTracking = true });
        config.Bind<DisposeCallback>().ToSelf().InSingletonScope();
        config.Bind<TrackedSingleton>().ToSelf().InSingletonScope();
        config.Bind<TrackedObject>().ToSelf().InTransientScope();

        var resolver = config.ToResolver();
        var callback = resolver.Get<DisposeCallback>();
        var singleton = resolver.Get<TrackedSingleton>();
        var transient = resolver.Get<TrackedObject>();
        resolver.Get<TrackedSingleton>();

        resolver.Dispose();

        Assert.Equal([transient, singleton], callback.Disposed);
    }

    [Fact]
    public void TransientDisposedByOwnerScope()
    {
        var config = new ResolverConfig();
        config.UseOption(new ResolverOption { DisposalTracking = true });
        config.Bind<DisposeCallback>().ToSelf().InSingletonScope();
        config.Bind<TrackedObject>().ToSelf().InTransientScope();

        var resolver = config.ToResolver();
        var callback = resolver.Get<DisposeCallback>();
        var rootObject = resolver.Get<TrackedObject>();

        var child = resolver.CreateChildResolver();
        var scoped1 = child.Get<TrackedObject>();
        var scoped2 = child.Get<TrackedObject>();
        child.Dispose();

        Assert.Equal([scoped2, scoped1], callback.Disposed);

        resolver.Dispose();

        Assert.Equal([scoped2, scoped1, rootObject], callback.Disposed);
    }

    [Fact]
    public void TransientOfDisposedChildIsNotTrackedByNextChild()
    {
        var config = new ResolverConfig();
        config.UseOption(new ResolverOption { DisposalTracking = true });
        config.Bind<DisposeCallback>().ToSelf().InSingletonScope();
        config.Bind<TrackedObject>().ToSelf().InTransientScope();

        using var resolver = config.ToResolver();
        var callback = resolver.Get<DisposeCallback>();
        var child1 = resolver.CreateChildResolver();
        child1.Dispose();
        var child2 = resolver.CreateChildResolver();

        Assert.Throws<ObjectDisposedException>(child1.Get<TrackedObject>);

        var count = callback.Disposed.Count;
        child2.Dispose();

        Assert.Equal(count, callback.Disposed.Count);
    }

    [Fact]
    public void CallbackFactoryDisposableTracked()
    {
        var config = new ResolverConfig();
        config.UseOption(new ResolverOption { DisposalTracking = true });
        config.Bind<DisposeCallback>().ToSelf().InSingletonScope();
        config.Bind<TrackedObject>().ToMethod(static r => new TrackedObject(r.Get<DisposeCallback>())).InTransientScope();

        var resolver = config.ToResolver();
        var callback = resolver.Get<DisposeCallback>();
        var obj = resolver.Get<TrackedObject>();

        resolver.Dispose();

        Assert.Equal([obj], callback.Disposed);
    }

    [Fact]
    public void TrackedDependencyIsPassedToInterfaceParameter()
    {
        var config = new ResolverConfig();
        config.UseOption(new ResolverOption { DisposalTracking = true });
        config.Bind<DisposeCallback>().ToSelf().InSingletonScope();
        config.Bind<IDisposable>().To<TrackedObject>().InTransientScope();
        config.Bind<TrackedConsumer>().ToSelf().InTransientScope();

        var resolver = config.ToResolver();
        var callback = resolver.Get<DisposeCallback>();
        var consumer = resolver.Get<TrackedConsumer>();

        resolver.Dispose();

        Assert.IsType<TrackedObject>(consumer.Dependency);
        Assert.Equal([consumer.Dependency], callback.Disposed);
    }

    [Fact]
    public void ConstantNotTracked()
    {
        var callback = new DisposeCallback();
        using var constant = new TrackedObject(callback);

        var config = new ResolverConfig();
        config.UseOption(new ResolverOption { DisposalTracking = true });
        config.Bind<TrackedObject>().ToConstant(constant);

        var resolver = config.ToResolver();
        resolver.Get<TrackedObject>();
        resolver.Dispose();

        Assert.Empty(callback.Disposed);
    }

    [Fact]
    public void TransientNotTrackedWithoutOption()
    {
        var config = new ResolverConfig();
        config.Bind<DisposeCallback>().ToSelf().InSingletonScope();
        config.Bind<TrackedObject>().ToSelf().InTransientScope();

        var resolver = config.ToResolver();
        var callback = resolver.Get<DisposeCallback>();
        resolver.Get<TrackedObject>();

        resolver.Dispose();

        Assert.Empty(callback.Disposed);
    }

    [Fact]
    public void CustomScopeKeepsOwnershipAndIsNotDoubleDisposed()
    {
        var config = new ResolverConfig();
        config.UseOption(new ResolverOption { DisposalTracking = true });
        config.Bind<DisposeCallback>().ToSelf().InSingletonScope();
        config.Bind<TrackedObject>().ToSelf().InScope(static _ => new CachingScope());

        var resolver = config.ToResolver();
        var callback = resolver.Get<DisposeCallback>();
        var obj1 = resolver.Get<TrackedObject>();
        var obj2 = resolver.Get<TrackedObject>();

        Assert.Same(obj1, obj2);

        resolver.Dispose();

        Assert.Empty(callback.Disposed);
    }

    public sealed class CachingScope : IScope
    {
        private object? value;

        public bool TransferDisposal() => false;

        public IScope Copy(ComponentContainer components) => this;

        public Func<IResolver, object> Create(IResolver resolver, Func<IResolver, object> factory)
        {
            return r => value ??= factory(r);
        }
    }

    [Fact]
    public void CustomScopeCanTransferDisposalLikeBuiltInScopes()
    {
        var config = new ResolverConfig();
        config.UseOption(new ResolverOption { DisposalTracking = true });
        config.Bind<DisposeCallback>().ToSelf().InSingletonScope();
        config.Bind<TrackedSingleton>().ToSelf().InSingletonScope();
        config.Bind<TrackedObject>().ToSelf().InScope(static _ => new TransferringScope());

        var resolver = config.ToResolver();
        var callback = resolver.Get<DisposeCallback>();
        var singleton = resolver.Get<TrackedSingleton>();
        var scoped = resolver.Get<TrackedObject>();
        resolver.Get<TrackedObject>();

        resolver.Dispose();

        Assert.Equal([scoped, singleton], callback.Disposed);
    }

    public sealed class TransferringScope : IScope
    {
        private object? value;

        public bool TransferDisposal() => true;

        public IScope Copy(ComponentContainer components) => this;

        public Func<IResolver, object> Create(IResolver resolver, Func<IResolver, object> factory)
        {
            return r => value ??= factory(r);
        }
    }

    [Fact]
    public void TransientAndComponentsDisposedWhenOneThrowsOnResolverDispose()
    {
        var config = new ResolverConfig();
        config.UseOption(new ResolverOption { DisposalTracking = true });
        config.Components.Add<DisposableComponent>();
        config.Bind<DisposeCallback>().ToSelf().InSingletonScope();
        config.Bind<TrackedObject>().ToSelf().InTransientScope();
        config.Bind<ThrowingObject>().ToSelf().InTransientScope();

        var resolver = config.ToResolver();
        var component = resolver.Components.Get<DisposableComponent>();
        var callback = resolver.Get<DisposeCallback>();
        var first = resolver.Get<TrackedObject>();
        var middle = resolver.Get<ThrowingObject>();
        var last = resolver.Get<TrackedObject>();

        Assert.Throws<InvalidOperationException>(resolver.Dispose);
        Assert.Equal([last, middle, first], callback.Disposed);
        Assert.True(component.Disposed);
    }

    [Fact]
    public void LaterExceptionThrownWhenTwoThrowOnChildDispose()
    {
        var config = new ResolverConfig();
        config.UseOption(new ResolverOption { DisposalTracking = true });
        config.Bind<DisposeCallback>().ToSelf().InSingletonScope();
        config.Bind<ThrowingObject>().ToSelf().InContainerScope();
        config.Bind<ThrowingConsumer>().ToSelf().InTransientScope();

        using var resolver = config.ToResolver();
        var callback = resolver.Get<DisposeCallback>();
        var child = resolver.CreateChildResolver();
        var consumer = child.Get<ThrowingConsumer>();

        Assert.Throws<InvalidOperationException>(child.Dispose);
        Assert.Equal([consumer, consumer.Dependency], callback.Disposed);
    }

    public sealed class DisposeCallback
    {
        private readonly List<object> disposed = [];

        public IReadOnlyList<object> Disposed => disposed;

        public void Add(object instance)
        {
            disposed.Add(instance);
        }
    }

    public sealed class TrackedObject : IDisposable
    {
        private readonly DisposeCallback callback;

        public TrackedObject(DisposeCallback callback)
        {
            this.callback = callback;
        }

        public void Dispose()
        {
            callback.Add(this);
        }
    }

    public sealed class TrackedSingleton : IDisposable
    {
        private readonly DisposeCallback callback;

        public TrackedSingleton(DisposeCallback callback)
        {
            this.callback = callback;
        }

        public void Dispose()
        {
            callback.Add(this);
        }
    }

    public sealed class TrackedConsumer
    {
        public IDisposable Dependency { get; }

        public TrackedConsumer(IDisposable dependency)
        {
            Dependency = dependency;
        }
    }

    public sealed class ThrowingObject : IDisposable
    {
        private readonly DisposeCallback callback;

        public ThrowingObject(DisposeCallback callback)
        {
            this.callback = callback;
        }

        public void Dispose()
        {
            callback.Add(this);
#pragma warning disable CA1065
            throw new InvalidOperationException();
#pragma warning restore CA1065
        }
    }

    public sealed class ThrowingConsumer : IDisposable
    {
        private readonly DisposeCallback callback;

        public ThrowingObject Dependency { get; }

        public ThrowingConsumer(DisposeCallback callback, ThrowingObject dependency)
        {
            this.callback = callback;
            Dependency = dependency;
        }

        public void Dispose()
        {
            callback.Add(this);
#pragma warning disable CA1065
            throw new NotSupportedException();
#pragma warning restore CA1065
        }
    }

    public sealed class DisposableComponent : IDisposable
    {
        public bool Disposed { get; private set; }

        public void Dispose()
        {
            Disposed = true;
        }
    }
}
