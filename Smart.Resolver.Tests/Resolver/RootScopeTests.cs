namespace Smart.Resolver;

public sealed class RootScopeTests
{
    [Fact]
    public void RootScopeIsNullByDefault()
    {
        using var resolver = new ResolverConfig().ToResolver();

        Assert.Null(resolver.RootScope);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ContainerScopedObjectOfSingletonIsSharedWithRootScope(bool disposalTracking)
    {
        var config = new ResolverConfig();
        config.UseOption(new ResolverOption { DisposalTracking = disposalTracking, RootScope = true });
        config.Bind<ScopedObject>().ToSelf().InContainerScope();
        config.Bind<SingletonObject>().ToSelf().InSingletonScope();

        var resolver = config.ToResolver();
        SingletonObject singleton;
        using (var child = resolver.CreateChildResolver())
        {
            singleton = child.Get<SingletonObject>();

            Assert.NotSame(singleton.Scoped, child.Get<ScopedObject>());
        }

        Assert.Same(singleton, resolver.Get<SingletonObject>());
        Assert.Same(singleton.Scoped, resolver.RootScope!.Get<ScopedObject>());
        Assert.False(singleton.Scoped.Disposed);

        resolver.Dispose();

        Assert.True(singleton.Scoped.Disposed);
        Assert.True(singleton.Disposed);
    }

    [Fact]
    public void RootScopeIsNotUsedAfterResolverDisposed()
    {
        var config = new ResolverConfig();
        config.UseOption(new ResolverOption { RootScope = true });
        config.Bind<ScopedObject>().ToSelf().InContainerScope();

        var resolver = config.ToResolver();
        var rootScope = resolver.RootScope!;
        rootScope.Get<ScopedObject>();
        resolver.Dispose();

        Assert.Throws<ObjectDisposedException>(rootScope.Get<ScopedObject>);

        using var other = config.ToResolver();
        using var child = other.CreateChildResolver();

        Assert.NotSame(other.RootScope!.Get<ScopedObject>(), child.Get<ScopedObject>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void SingletonIsDisposedWhenRootScopeDisposalThrows(bool disposalTracking)
    {
        var config = new ResolverConfig();
        config.UseOption(new ResolverOption { DisposalTracking = disposalTracking, RootScope = true });
        config.Bind<ThrowingObject>().ToSelf().InContainerScope();
        config.Bind<ScopedObject>().ToSelf().InSingletonScope();

        var resolver = config.ToResolver();
        var singleton = resolver.Get<ScopedObject>();
        resolver.RootScope!.Get<ThrowingObject>();

        Assert.Throws<InvalidOperationException>(resolver.Dispose);
        Assert.True(singleton.Disposed);
    }

    [Fact]
    public void ContainerScopedFactoryReturningNullIsCalledOncePerContainer()
    {
        var count = 0;
        var config = new ResolverConfig();
        config.Bind<ScopedObject>().ToMethod(_ =>
        {
            count++;
            return null!;
        }).InContainerScope();

        using var resolver = config.ToResolver();
        for (var i = 1; i <= 2; i++)
        {
            using var child = resolver.CreateChildResolver();

            Assert.Null(child.Get<ScopedObject>());
            Assert.Null(child.Get<ScopedObject>());
            Assert.Equal(i, count);
        }
    }

    [Fact]
    public void ManyContainerScopedFactoriesReturningNullAreCalledOnce()
    {
        var count = 0;
        var config = new ResolverConfig();
        for (var i = 0; i < 20; i++)
        {
            config.Bind<ScopedObject>().ToMethod(_ =>
            {
                count++;
                return null!;
            }).InContainerScope().Keyed(i);
        }

        using var resolver = config.ToResolver();
        using var child = resolver.CreateChildResolver();
        for (var i = 0; i < 40; i++)
        {
            Assert.Null(child.Get<ScopedObject>(i % 20));
        }

        Assert.Equal(20, count);
    }

    public sealed class ScopedObject : IDisposable
    {
        public bool Disposed { get; private set; }

        public void Dispose()
        {
            Disposed = true;
        }
    }

    public sealed class ThrowingObject : IDisposable
    {
        public void Dispose()
        {
#pragma warning disable CA1065
            throw new InvalidOperationException();
#pragma warning restore CA1065
        }
    }

    public sealed class SingletonObject : IDisposable
    {
        public ScopedObject Scoped { get; }

        public bool Disposed { get; private set; }

        public SingletonObject(ScopedObject scoped)
        {
            Scoped = scoped;
        }

        public void Dispose()
        {
            Disposed = true;
        }
    }
}
