namespace Smart.Resolver;

using Smart.Resolver.Mocks;

#pragma warning disable CA2263
public sealed class StandardResolverTests
{
    [Fact]
    public void SelfResolved()
    {
        var config = new ResolverConfig();

        using var resolver = config.ToResolver();
        var obj = resolver.Get<SmartResolver>();

        Assert.Same(resolver, obj);
    }

    [Fact]
    public void SelfCanResolved()
    {
        var config = new ResolverConfig();

        using var resolver = config.ToResolver();
        var result = resolver.CanGet<SmartResolver>();

        Assert.True(result);
    }

    [Fact]
    public void SelfResolvedAsServiceProvider()
    {
        var config = new ResolverConfig();

        using var resolver = config.ToResolver();
        var obj = resolver.Get<IServiceProvider>();

        Assert.Same(resolver, obj);
    }

    [Fact]
    public void SelfCanResolvedAsServiceProvider()
    {
        var config = new ResolverConfig();

        using var resolver = config.ToResolver();
        var result = resolver.CanGet<IServiceProvider>();

        Assert.True(result);
    }

    [Fact]
    public void ObjectIsResolvedWhenBindIsExist()
    {
        var config = new ResolverConfig();
        config.Bind<SimpleObject>().ToSelf().InTransientScope();

        using var resolver = config.ToResolver();
        var obj = resolver.Get<SimpleObject>();

        Assert.NotNull(obj);
    }

    [Fact]
    public void ObjectIsResolvedWhenBindIsNotExist()
    {
        var config = new ResolverConfig().UseAutoBinding();

        using var resolver = config.ToResolver();
        var obj = resolver.Get<SimpleObject>();

        Assert.NotNull(obj);
    }

    [Fact]
    public void ObjectCanResolvedWhenBindIsExist()
    {
        var config = new ResolverConfig();
        config.Bind<SimpleObject>().ToSelf().InTransientScope();

        using var resolver = config.ToResolver();
        var result = resolver.CanGet<SimpleObject>();

        Assert.True(result);
    }

    [Fact]
    public void ObjectCanResolvedWhenBindIsNotExist()
    {
        var config = new ResolverConfig().UseAutoBinding();

        using var resolver = config.ToResolver();
        var result = resolver.CanGet<SimpleObject>();

        Assert.True(result);
    }

    [Fact]
    public void ObjectIsResolvedWhenMultiBindIsExist()
    {
        var config = new ResolverConfig();
        config.Bind<SimpleObject>().ToSelf().InTransientScope();
        config.Bind<SimpleObject>().ToSelf().InTransientScope();

        using var resolver = config.ToResolver();
        Assert.NotNull(resolver.Get<SimpleObject>());
    }

    [Fact]
    public void ObjectCanResolvedWhenMultiBindIsExist()
    {
        var config = new ResolverConfig();
        config.Bind<SimpleObject>().ToSelf().InTransientScope();
        config.Bind<SimpleObject>().ToSelf().InTransientScope();

        using var resolver = config.ToResolver();
        var result = resolver.CanGet<SimpleObject>();

        Assert.True(result);
    }

    [Fact]
    public void InterfaceIsNotResolvedWhenBindIsNotExist()
    {
        var config = new ResolverConfig();

        using var resolver = config.ToResolver();
        Assert.Null(resolver.Get<IService>());
    }

    [Fact]
    public void InterfaceIsNotCanResolvedWhenBindIsNotExist()
    {
        var config = new ResolverConfig();

        using var resolver = config.ToResolver();
        var result = resolver.CanGet<IService>();

        Assert.False(result);
    }

    [Fact]
    public void ObjectIsAllResolvedWhenMultiBinding()
    {
        var config = new ResolverConfig();
        config.Bind<SimpleObject>().ToSelf().InSingletonScope().Keyed("foo");
        config.Bind<SimpleObject>().ToSelf().InSingletonScope().Keyed("bar");

        using var resolver = config.ToResolver();
        var objects = resolver.GetAll<SimpleObject>();

        foreach (var obj in objects)
        {
            Assert.Equal(typeof(SimpleObject), obj.GetType());
        }
    }

    [Fact]
    public void AllObjectsAreEnumeratedInNestedLoop()
    {
        var config = new ResolverConfig();
        config.Bind<IService>().To<Service1>().InSingletonScope();
        config.Bind<IService>().To<Service2>().InSingletonScope();

        using var resolver = config.ToResolver();
        var objects = Enumerable.Repeat(resolver.GetAll<IService>(), 2).ToArray();

        var pairs = new List<(Type, Type)>();
        foreach (var x in objects[0])
        {
            foreach (var y in objects[1])
            {
                pairs.Add((x.GetType(), y.GetType()));
            }
        }

        Assert.Equal(
            [
                (typeof(Service1), typeof(Service1)),
                (typeof(Service1), typeof(Service2)),
                (typeof(Service2), typeof(Service1)),
                (typeof(Service2), typeof(Service2))
            ],
            pairs);
    }

    [Fact]
    public void AllObjectsByTypeAreEnumeratedAtSameTime()
    {
        var config = new ResolverConfig();
        config.Bind<IService>().To<Service1>().InSingletonScope();
        config.Bind<IService>().To<Service2>().InSingletonScope();

        using var resolver = config.ToResolver();
        var objects = Enumerable.Repeat(resolver.GetAll(typeof(IService)), 2).ToArray();

        var pairs = objects[0].Zip(objects[1]).ToArray();

        Assert.Equal(2, pairs.Length);
        Assert.All(pairs, static x => Assert.Same(x.First, x.Second));
    }

    [Fact]
    public void UseCaseForWebControllerAndService()
    {
        var config = new ResolverConfig();
        config.Bind<IService>().To<Service>().InSingletonScope();
        config.Bind<Controller>().ToSelf();

        using var resolver = config.ToResolver();
        var controller1 = (Controller)resolver.Get(typeof(Controller));
        var controller2 = (Controller)resolver.Get(typeof(Controller));

        Assert.NotSame(controller1, controller2);
        Assert.Same(controller1.Service, controller2.Service);
    }
}
