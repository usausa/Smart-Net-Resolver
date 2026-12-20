namespace Smart.Resolver;

using Smart.ComponentModel;
using Smart.Resolver.Bindings;
using Smart.Resolver.Handlers;
using Smart.Resolver.Mocks;
using Smart.Resolver.Providers;

#pragma warning disable CA2263
public sealed class ResolverTests
{
    [Fact]
    public void ObjectBindingCreatedBySelfMissingResolver()
    {
        var config = new ResolverConfig().UseAutoBinding();
        using var resolver = config.ToResolver();
        var obj = resolver.Get<SimpleObject>();

        Assert.NotNull(obj);
    }

    [Fact]
    public void ObjectBindingCreatedByOpenGenericMissingResolver()
    {
        var config = new ResolverConfig().UseOpenGenericBinding();
        config
            .Bind(typeof(IGenericService<>))
            .To(typeof(GenericService<>));

        using var resolver = config.ToResolver();
        var obj = resolver.Get(typeof(IGenericService<int>));

        Assert.NotNull(obj);
        Assert.Equal(typeof(GenericService<int>), obj.GetType());
    }

    public interface IGenericService<out T>
    {
        T Create();
    }

    public sealed class GenericService<T> : IGenericService<T>
    {
        public T Create() => default!;
    }

    [Fact]
    public void ObjectBindingCreatedByAssignableMissingResolver()
    {
        var config = new ResolverConfig().UseAssignableBinding();
        config.Bind(typeof(ExecuteService)).ToSelf().InSingletonScope();

        using var resolver = config.ToResolver();
        var obj = resolver.Get<ExecuteService>();
        var obj1 = resolver.Get<IExecuteService>();
        var obj2 = resolver.Get<ExecuteServiceBase>();

        Assert.NotNull(obj);
        Assert.NotNull(obj1);
        Assert.NotNull(obj2);
        Assert.Same(obj1, obj);
        Assert.Same(obj2, obj);
    }

    public interface IExecuteService
    {
        void Execute();
    }

    public abstract class ExecuteServiceBase : IExecuteService
    {
        public void Execute()
        {
            OnExecute();
        }

        protected abstract void OnExecute();
    }

    public sealed class ExecuteService : ExecuteServiceBase
    {
        protected override void OnExecute()
        {
        }
    }

    [Fact]
    public void ObjectBindingCreatedByArrayMissingResolver()
    {
        var config = new ResolverConfig().UseArrayBinding();
        config.Bind<IMultipleService>().To<MultipleService1>().InSingletonScope();
        config.Bind<IMultipleService>().To<MultipleService2>().InSingletonScope();
        config.Bind<IMultipleService>().To<MultipleService3>().InSingletonScope();

        using var resolver = config.ToResolver();
        var objects = resolver.Get<IEnumerable<IMultipleService>>();

        Assert.NotNull(objects);
        Assert.Equal(3, objects.Count());
    }

    [Fact]
    public void SingletonAndTransientAreResolvedInArray()
    {
        var config = new ResolverConfig().UseArrayBinding();
        config.Bind<IMultipleService>().To<MultipleService1>().InSingletonScope();
        config.Bind<IMultipleService>().To<MultipleService2>().InTransientScope();
        config.Bind<IMultipleService>().To<MultipleService3>().InSingletonScope();

        using var resolver = config.ToResolver();
        var first = resolver.Get<IEnumerable<IMultipleService>>().ToArray();
        var second = resolver.Get<IEnumerable<IMultipleService>>().ToArray();

        Assert.IsType<MultipleService1>(first[0]);
        Assert.IsType<MultipleService2>(first[1]);
        Assert.IsType<MultipleService3>(first[2]);
        Assert.Same(first[0], second[0]);
        Assert.NotSame(first[1], second[1]);
        Assert.Same(first[2], second[2]);
    }

    [Fact]
    public void ConstantsAreResolvedInArray()
    {
        var constant1 = new MultipleService1();
        var constant2 = new MultipleService2();
        var config = new ResolverConfig().UseArrayBinding();
        config.Bind<IMultipleService>().ToConstant(constant1);
        config.Bind<IMultipleService>().ToConstant(constant2);
        config.Bind<IMultipleService>().To<MultipleService3>().InTransientScope();

        using var resolver = config.ToResolver();
        var objects = resolver.Get<IEnumerable<IMultipleService>>().ToArray();

        Assert.Same(constant1, objects[0]);
        Assert.Same(constant2, objects[1]);
        Assert.IsType<MultipleService3>(objects[2]);
    }

    [Fact]
    public void ArrayOfConstantsAndSingletonsAreSame()
    {
        var config = new ResolverConfig().UseArrayBinding();
        config.Bind<IMultipleService>().ToConstant(new MultipleService1());
        config.Bind<IMultipleService>().To<MultipleService2>().InSingletonScope();

        using var resolver = config.ToResolver();
        var first = resolver.Get<IEnumerable<IMultipleService>>();
        var second = resolver.Get<IEnumerable<IMultipleService>>();

        Assert.Same(first, second);
    }

    public interface IMultipleService
    {
        void Execute();
    }

    public sealed class MultipleService1 : IMultipleService
    {
        public void Execute()
        {
        }
    }

    public sealed class MultipleService2 : IMultipleService
    {
        public void Execute()
        {
        }
    }

    public sealed class MultipleService3 : IMultipleService
    {
        public void Execute()
        {
        }
    }

    [Fact]
    public void ObjectBindingCreatedByCustomBindingResolver()
    {
        var config = new ResolverConfig();
        var typeMap = new Dictionary<Type, Type>
        {
            [typeof(IService)] = typeof(Service)
        };
        config.UseMissingHandler(new CustomMissingHandler(typeMap));

        using var resolver = config.ToResolver();
        var obj = resolver.Get<IService>();

        Assert.NotNull(obj);
    }

    public sealed class CustomMissingHandler : IMissingHandler
    {
        private readonly Dictionary<Type, Type> typeMap;

        public CustomMissingHandler(Dictionary<Type, Type> typeMap)
        {
            this.typeMap = typeMap;
        }

        public IEnumerable<Binding> Handle(ComponentContainer components, BindingTable table, Type type)
        {
            if (!typeMap.TryGetValue(type, out _))
            {
                return [];
            }

            return [new Binding(type, new StandardProvider(typeof(Service), components))];
        }
    }
}
