namespace Smart.Resolver;

using Smart.ComponentModel;
using Smart.Resolver.Constraints;
using Smart.Resolver.Mocks;
using Smart.Resolver.Scopes;

public sealed class ScopeTests
{
    [Fact]
    public void ObjectInTransientScopeAreNotSame()
    {
        var config = new ResolverConfig();
        config.Bind<SimpleObject>().ToSelf().InTransientScope();

        using var resolver = config.ToResolver();
        var obj1 = resolver.Get<SimpleObject>();
        var obj2 = resolver.Get<SimpleObject>();

        Assert.NotSame(obj1, obj2);
    }

    [Fact]
    public void ObjectInSingletonScopeAreSame()
    {
        var config = new ResolverConfig();
        config.Bind<SimpleObject>().ToSelf().InSingletonScope();

        using var resolver = config.ToResolver();
        var obj1 = resolver.Get<SimpleObject>();
        var obj2 = resolver.Get<SimpleObject>();

        Assert.Same(obj1, obj2);
    }

    [Fact]
    public void ObjectInContainerScopeOfSameChildAreSame()
    {
        var config = new ResolverConfig();
        config.Bind<SimpleObject>().ToSelf().InContainerScope();

        using var resolver = config.ToResolver();
        using var child = resolver.CreateChildResolver();
        var obj1 = child.Get<SimpleObject>();
        var obj2 = child.Get<SimpleObject>();

        Assert.Same(obj1, obj2);
    }

    [Fact]
    public void ObjectInContainerScopeOfDifferentChildAreDifferent()
    {
        var config = new ResolverConfig();
        config.Bind<SimpleObject>().ToSelf().InContainerScope();

        using var resolver = config.ToResolver();
        using var child1 = resolver.CreateChildResolver();
        using var child2 = resolver.CreateChildResolver();
        var obj1 = child1.Get<SimpleObject>();
        var obj2 = child2.Get<SimpleObject>();

        Assert.NotSame(obj1, obj2);
    }

    [Fact]
    public void ObjectInContainerScopeOfParentAreDifferent()
    {
        var config = new ResolverConfig();
        config.Bind<SimpleObject>().ToSelf().InContainerScope();

        using var resolver = config.ToResolver();
        var obj1 = resolver.Get<SimpleObject>();
        var obj2 = resolver.Get<SimpleObject>();

        Assert.NotSame(obj1, obj2);
    }

    [Fact]
    public void ObjectInContainerScopeIsPassedToInterfaceParameter()
    {
        var config = new ResolverConfig();
        config.Bind<IService>().To<Service>().InContainerScope();
        config.Bind<Controller>().ToSelf().InTransientScope();

        using var resolver = config.ToResolver();
        using var child1 = resolver.CreateChildResolver();
        using var child2 = resolver.CreateChildResolver();
        var controller1 = child1.Get<Controller>();
        var controller2 = child1.Get<Controller>();
        var controller3 = child2.Get<Controller>();

        Assert.IsType<Service>(controller1.Service);
        Assert.Same(controller1.Service, controller2.Service);
        Assert.NotSame(controller1.Service, controller3.Service);
    }

    [Fact]
    public void ObjectInContainerScopeIsCreatedOnceWhenDependencyGrowsSlot()
    {
        var config = new ResolverConfig();
        config.Bind<GrowConsumer>().ToSelf().InContainerScope();
        config.Bind<SimpleObject>().ToSelf().InContainerScope();
        for (var i = 0; i < 16; i++)
        {
            config.Bind<Service>().ToSelf().InContainerScope();
        }

        config.Bind<GrowDependency>().ToSelf().InContainerScope();

        using var resolver = config.ToResolver();
        using var child = resolver.CreateChildResolver();
        child.Get<SimpleObject>();
        var obj1 = child.Get<GrowConsumer>();
        var obj2 = child.Get<GrowConsumer>();

        Assert.Same(obj1, obj2);
    }

    [Fact]
    public void ObjectInContainerScopeDoesNotGrowSlotWhenOtherResolversAreCreated()
    {
        var config = new ResolverConfig();
        config.Bind<SimpleObject>().ToSelf().InContainerScope();
        for (var i = 0; i < 1000; i++)
        {
            config.ToResolver().Dispose();
        }

        using var resolver = config.ToResolver();
        var children = Enumerable.Repeat(resolver, 8).Select(static x => x.CreateChildResolver()).ToArray();
        var allocated = children.Min(static x =>
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            x.Get<SimpleObject>();
            return GC.GetAllocatedBytesForCurrentThread() - before;
        });

        Assert.InRange(allocated, 0, 99);
    }

    [Fact]
    public void ObjectInContainerScopeOfDifferentResolverAreIndependent()
    {
        var config1 = new ResolverConfig();
        config1.Bind<SimpleObject>().ToSelf().InContainerScope();
        var config2 = new ResolverConfig();
        config2.Bind<Service>().ToSelf().InContainerScope();

        using var resolver1 = config1.ToResolver();
        using var resolver2 = config2.ToResolver();
        var child1 = resolver1.CreateChildResolver();
        child1.Get<SimpleObject>();
        child1.Dispose();
        using var child2 = resolver2.CreateChildResolver();

        Assert.IsType<Service>(child2.Get<Service>());
    }

    [Fact]
    public void ObjectInContainerScopeIsCreatedForEachTypeOfOpenGeneric()
    {
        var config = new ResolverConfig().UseOpenGenericBinding();
        config.Bind(typeof(GenericObject<>)).ToSelf().InContainerScope();

        using var resolver = config.ToResolver();
        using var child = resolver.CreateChildResolver();
        var obj1 = child.Get<GenericObject<int>>();
        var obj2 = child.Get<GenericObject<string>>();

        Assert.IsType<GenericObject<int>>(obj1);
        Assert.IsType<GenericObject<string>>(obj2);
        Assert.Same(obj1, child.Get<GenericObject<int>>());
        Assert.Same(obj2, child.Get<GenericObject<string>>());
    }

    [Fact]
    public void ObjectInContainerScopeIsCreatedForEachKeyOfMatchAnyConstraint()
    {
        var config = new ResolverConfig();
        config.Bind<SimpleObject>().ToSelf().InContainerScope().Constraint(MatchAnyConstraint.Instance);

        using var resolver = config.ToResolver();
        using var child = resolver.CreateChildResolver();
        var obj1 = child.Get<SimpleObject>("key1");
        var obj2 = child.Get<SimpleObject>("key2");

        Assert.NotSame(obj1, obj2);
        Assert.Same(obj1, child.Get<SimpleObject>("key1"));
        Assert.Same(obj2, child.Get<SimpleObject>("key2"));
    }

    [Fact]
    public void ObjectInCustomScope()
    {
        var config = new ResolverConfig();
        config.Bind<SimpleObject>().ToSelf().InScope(static _ => new CustomScope());

        using var resolver = config.ToResolver();
        var obj1 = resolver.Get<SimpleObject>();
        var obj2 = resolver.Get<SimpleObject>();

        Assert.Same(obj1, obj2);
    }

    [Fact]
    public void ObjectInSingletonScopeAreDisposedWhenResolverDisposed()
    {
        var config = new ResolverConfig();
        config.Bind<DisposeTrackingObject>().ToSelf().InSingletonScope();

        DisposeTrackingObject obj;
        using (var resolver = config.ToResolver())
        {
            obj = resolver.Get<DisposeTrackingObject>();
        }

        Assert.True(obj.Disposed);
    }

    [Fact]
    public void ObjectInContainerScopeIsDisposedOnceWhenChildResolverDisposedTwice()
    {
        var config = new ResolverConfig();
        config.Bind<DisposeCountingObject>().ToSelf().InContainerScope();

        using var resolver = config.ToResolver();
        var child = resolver.CreateChildResolver();
        var obj = child.Get<DisposeCountingObject>();

        child.Dispose();
        child.Dispose();

        Assert.Equal(1, obj.DisposeCount);
    }

    [Fact]
    public void ObjectInContainerScopeIsNotResolvedFromDisposedChildResolver()
    {
        var config = new ResolverConfig();
        config.Bind<SimpleObject>().ToSelf().InContainerScope();

        using var resolver = config.ToResolver();
        var child1 = resolver.CreateChildResolver();
        var obj1 = child1.Get<SimpleObject>();
        child1.Dispose();
        using var child2 = resolver.CreateChildResolver();
        var obj2 = child2.Get<SimpleObject>();

        Assert.Throws<ObjectDisposedException>(child1.Get<SimpleObject>);
        Assert.NotSame(obj1, obj2);
        Assert.Same(obj2, child2.Get<SimpleObject>());
    }

    [Fact]
    public void ObjectIsNotResolvedFromDisposedResolver()
    {
        var config = new ResolverConfig();
        config.Bind<DisposeTrackingObject>().ToSelf().InSingletonScope();
        config.Bind<SimpleObject>().ToSelf().InTransientScope();

        var resolver = config.ToResolver();
        resolver.Get<DisposeTrackingObject>();
        resolver.Get<SimpleObject>();
        resolver.Dispose();

        Assert.Throws<ObjectDisposedException>(resolver.Get<DisposeTrackingObject>);
        Assert.Throws<ObjectDisposedException>(resolver.Get<SimpleObject>);
    }

    [Fact]
    public void ObjectIsNotResolvedFromChildOfDisposedResolver()
    {
        var config = new ResolverConfig();
        config.Bind<SimpleObject>().ToSelf().InContainerScope();

        var resolver = config.ToResolver();
        using var child = resolver.CreateChildResolver();
        child.Get<SimpleObject>();
        resolver.Dispose();

        Assert.Throws<ObjectDisposedException>(child.Get<SimpleObject>);
    }

    [Fact]
    public void ObjectInContainerScopeAreDisposedInReverseCreationOrder()
    {
        var order = new DisposeOrder();
        var config = new ResolverConfig();
        config.Bind<DisposeOrder>().ToConstant(order);
        config.Bind<OrderedDependency>().ToSelf().InContainerScope();
        config.Bind<OrderedConsumer>().ToSelf().InContainerScope();

        using var resolver = config.ToResolver();
        var child = resolver.CreateChildResolver();
        var consumer = child.Get<OrderedConsumer>();
        child.Dispose();

        Assert.Equal([consumer, consumer.Dependency], order.Disposed);
    }

    [Fact]
    public void ObjectInSingletonScopeAreDisposedInReverseCreationOrder()
    {
        var order = new DisposeOrder();
        var config = new ResolverConfig();
        config.Bind<DisposeOrder>().ToConstant(order);
        config.Bind<OrderedDependency>().ToSelf().InSingletonScope();
        config.Bind<OrderedConsumer>().ToSelf().InSingletonScope();

        var resolver = config.ToResolver();
        var consumer = resolver.Get<OrderedConsumer>();
        resolver.Dispose();

        Assert.Equal([consumer, consumer.Dependency], order.Disposed);
    }

    [Fact]
    public void ObjectInContainerScopeAreDisposedWhenOneThrows()
    {
        var order = new DisposeOrder();
        var config = new ResolverConfig();
        config.Bind<DisposeOrder>().ToConstant(order);
        config.Bind<OrderedDependency>().ToSelf().InContainerScope();
        config.Bind<ThrowingObject>().ToSelf().InContainerScope();
        config.Bind<OrderedConsumer>().ToSelf().InContainerScope();

        using var resolver = config.ToResolver();
        var child = resolver.CreateChildResolver();
        var first = child.Get<OrderedDependency>();
        var middle = child.Get<ThrowingObject>();
        var last = child.Get<OrderedConsumer>();

        Assert.Throws<InvalidOperationException>(child.Dispose);
        Assert.Equal([last, middle, first], order.Disposed);
    }

    [Fact]
    public void ObjectInSingletonScopeAreDisposedWhenOneThrows()
    {
        var order = new DisposeOrder();
        var config = new ResolverConfig();
        config.Bind<DisposeOrder>().ToConstant(order);
        config.Bind<OrderedDependency>().ToSelf().InSingletonScope();
        config.Bind<ThrowingObject>().ToSelf().InSingletonScope();
        config.Bind<OrderedConsumer>().ToSelf().InSingletonScope();

        var resolver = config.ToResolver();
        var first = resolver.Get<OrderedDependency>();
        var middle = resolver.Get<ThrowingObject>();
        var last = resolver.Get<OrderedConsumer>();

        Assert.Throws<InvalidOperationException>(resolver.Dispose);
        Assert.Equal([last, middle, first], order.Disposed);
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

    public sealed class ThrowingObject : IDisposable
    {
        private readonly DisposeOrder order;

        public ThrowingObject(DisposeOrder order)
        {
            this.order = order;
        }

        public void Dispose()
        {
            order.Add(this);
#pragma warning disable CA1065
            throw new InvalidOperationException();
#pragma warning restore CA1065
        }
    }

    public sealed class GrowDependency;

    public sealed class GrowConsumer
    {
        public GrowDependency Dependency { get; }

        public GrowConsumer(GrowDependency dependency)
        {
            Dependency = dependency;
        }
    }

    public sealed class GenericObject<T>
    {
        public T Value { get; } = default!;
    }

    public sealed class DisposeTrackingObject : IDisposable
    {
        public bool Disposed { get; private set; }

        public void Dispose()
        {
            Disposed = true;
        }
    }

    public sealed class DisposeCountingObject : IDisposable
    {
        public int DisposeCount { get; private set; }

        public void Dispose()
        {
            DisposeCount++;
        }
    }

    public sealed class CustomScope : IScope
    {
        private static readonly ThreadLocal<Dictionary<CustomScope, object>> Cache =
            new(static () => []);

        public bool TransferDisposal() => false;

        public IScope Copy(ComponentContainer components)
        {
            return this;
        }

        public Func<IResolver, object> Create(IResolver resolver, Func<IResolver, object> factory)
        {
            return r =>
            {
                if (Cache.Value!.TryGetValue(this, out var value))
                {
                    return value;
                }

                value = factory(r);
                Cache.Value![this] = value;

                return value;
            };
        }
    }
}
