namespace Smart.Resolver;

using Smart.ComponentModel;
using Smart.Resolver.Bindings;
using Smart.Resolver.Handlers;
using Smart.Resolver.Injectors;
using Smart.Resolver.Mocks;

public sealed class ConcurrencyTests
{
    [Fact]
    public void FirstResolveWithAndWithoutKeyOnDifferentThreadsDoesNotDeadlock()
    {
        var pause = new PauseHandler(typeof(KeyedDependencyObject));
        var config = new ResolverConfig();
        config.Components.Add<IMissingHandler>(pause);
        config.Bind<SimpleObject>().ToSelf().InTransientScope();
        config.Bind<IService>().To<Service>().InTransientScope();
        config.Bind<KeyedDependencyObject>().ToSelf().InTransientScope().Keyed("key");

        using var resolver = config.ToResolver();
        var keyed = new Thread(static state => ((SmartResolver)state!).Get<KeyedDependencyObject>("key"))
        {
            IsBackground = true
        };
        keyed.Start(resolver);
        Assert.True(pause.WaitEntered(TimeSpan.FromSeconds(5)));

        var plain = new Thread(static state => ((SmartResolver)state!).Get<SimpleObject>())
        {
            IsBackground = true
        };
        plain.Start(resolver);
        var blocked = SpinWait.SpinUntil(() => (plain.ThreadState & ThreadState.WaitSleepJoin) != 0, TimeSpan.FromSeconds(5));
        pause.Release();

        Assert.True(blocked);
        Assert.True(keyed.Join(TimeSpan.FromSeconds(5)));
        Assert.True(plain.Join(TimeSpan.FromSeconds(5)));
    }

    [Fact]
    public void FirstInjectOnDifferentThreadsCreatesInjectorOnce()
    {
        var pause = new PauseInjector(typeof(SimpleObject));
        var config = new ResolverConfig();
        config.Components.Add<IInjector>(pause);

        using var resolver = config.ToResolver();
        var first = new Thread(static state => ((SmartResolver)state!).Inject(new SimpleObject()))
        {
            IsBackground = true
        };
        first.Start(resolver);
        Assert.True(pause.WaitEntered(TimeSpan.FromSeconds(5)));

        var second = new Thread(static state => ((SmartResolver)state!).Inject(new SimpleObject()))
        {
            IsBackground = true
        };
        second.Start(resolver);
        var waited = SpinWait.SpinUntil(() => (second.ThreadState & (ThreadState.WaitSleepJoin | ThreadState.Stopped)) != 0, TimeSpan.FromSeconds(5));
        pause.Release();

        Assert.True(waited);
        Assert.True(first.Join(TimeSpan.FromSeconds(5)));
        Assert.True(second.Join(TimeSpan.FromSeconds(5)));
        Assert.Equal(1, pause.CreateCount);
    }

    public sealed class KeyedDependencyObject
    {
        public IService Service { get; }

        public KeyedDependencyObject(IService service)
        {
            Service = service;
        }
    }

    private sealed class PauseHandler : IMissingHandler
    {
        private readonly Type target;

        private int entered;

        private int released;

        public PauseHandler(Type target)
        {
            this.target = target;
        }

        public bool WaitEntered(TimeSpan timeout) => SpinWait.SpinUntil(() => Volatile.Read(ref entered) != 0, timeout);

        public void Release() => Volatile.Write(ref released, 1);

        public IEnumerable<Binding> Handle(ComponentContainer components, BindingTable table, Type type)
        {
            if ((type == target) && (Interlocked.Exchange(ref entered, 1) == 0))
            {
                SpinWait.SpinUntil(() => Volatile.Read(ref released) != 0, TimeSpan.FromSeconds(10));
            }

            return [];
        }
    }

    private sealed class PauseInjector : IInjector
    {
        private readonly Type target;

        private int entered;

        private int released;

        private int created;

        public PauseInjector(Type target)
        {
            this.target = target;
        }

        public int CreateCount => Volatile.Read(ref created);

        public bool WaitEntered(TimeSpan timeout) => SpinWait.SpinUntil(() => Volatile.Read(ref entered) != 0, timeout);

        public void Release() => Volatile.Write(ref released, 1);

        public Action<IResolver, object>? CreateInjector(Type type, Binding binding)
        {
            if (type == target)
            {
                Interlocked.Increment(ref created);
                if (Interlocked.Exchange(ref entered, 1) == 0)
                {
                    SpinWait.SpinUntil(() => Volatile.Read(ref released) != 0, TimeSpan.FromSeconds(10));
                }
            }

            return null;
        }
    }
}
