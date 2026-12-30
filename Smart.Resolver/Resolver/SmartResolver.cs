namespace Smart.Resolver;

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Runtime.CompilerServices;

using Smart.ComponentModel;
using Smart.Linq;
using Smart.Resolver.Bindings;
using Smart.Resolver.Handlers;
using Smart.Resolver.Injectors;
using Smart.Resolver.Internal;
using Smart.Resolver.Providers;
using Smart.Resolver.Scopes;

#pragma warning disable CA1034
public sealed class SmartResolver : IResolver, IKernel, IDisposableTracker
{
    private readonly TypeHashArray<FactoryEntry> factoriesCache = new(128);

    private readonly TypeConstraintHashArray<FactoryEntry> factoriesCacheWithConstraint = new();

    private readonly TypeHashArray<Action<IResolver, object>[]> injectorsCache = new(64);

    private readonly Func<IResolver, object> nullFactory = static _ => default!;

    private readonly Lock sync = new();

    private readonly BindingTable table;

    private readonly IInjector[] injectors;

    private readonly IMissingHandler[] handlers;

    private readonly List<(Type Type, bool UseConstraint, object? Key)> creatingEntries = [];

    private readonly bool trackDisposables;

    private List<IDisposable?>? disposables;

    private int disposed;

    public ComponentContainer Components { get; }

    public SmartChildResolver? RootScope { get; }

    public SmartResolver(IResolverConfig config)
    {
        Components = config.CreateComponentContainer();

        injectors = Components.GetAll<IInjector>().ToArray();
        handlers = Components.GetAll<IMissingHandler>().ToArray();

        var options = Components.GetAll<ResolverOption>().ToArray();
        trackDisposables = options.Any(static x => x.DisposalTracking);
        if (options.Any(static x => x.RootScope))
        {
            RootScope = new SmartChildResolver(this, sync);
        }

        var order = 0;
        var tableEntries = new Dictionary<Type, List<Binding>>();

        foreach (var binding in config.CreateBindings(Components))
        {
            binding.Order = order++;
            if (!tableEntries.TryGetValue(binding.Type, out var list))
            {
                list = [];
                tableEntries[binding.Type] = list;
            }

            list.Add(binding);
        }

        tableEntries[typeof(IResolver)] = [new Binding(typeof(IResolver), new ConstantProvider<IResolver>(this), null, null, null, null, null) { Order = order++ }];
        tableEntries[typeof(SmartResolver)] = [new Binding(typeof(SmartResolver), new ConstantProvider<SmartResolver>(this), null, null, null, null, null) { Order = order++ }];

        if (!tableEntries.ContainsKey(typeof(IServiceProvider)))
        {
            tableEntries[typeof(IServiceProvider)] = [new Binding(typeof(IServiceProvider), new ConstantProvider<IServiceProvider>(this), null, null, null, null, null) { Order = order }];
        }

        table = new BindingTable(tableEntries.ToDictionary(static x => x.Key, static x => x.Value.ToArray()));
    }

    public void Dispose()
    {
        if (Interlocked.CompareExchange(ref disposed, 1, 0) == 1)
        {
            return;
        }

        lock (sync)
        {
            factoriesCache.Clear();
            factoriesCacheWithConstraint.Clear();
        }

        try
        {
            RootScope?.Dispose();
        }
        finally
        {
            try
            {
                var list = disposables;
                if (list is not null)
                {
                    lock (list)
                    {
                        DisposableHelper.DisposeDistinct(list);
                    }
                }
            }
            finally
            {
                Components.Dispose();
            }
        }
    }

    void IDisposableTracker.TrackDisposable(IDisposable disposable) => TrackDisposable(disposable);

    private void TrackDisposable(IDisposable disposable)
    {
        var list = Volatile.Read(ref disposables);
        if (list is null)
        {
            var created = new List<IDisposable?>();
            list = Interlocked.CompareExchange(ref disposables, created, null) ?? created;
        }

        lock (list)
        {
            list.Add(disposable);
        }
    }

    //--------------------------------------------------------------------------------
    // IServiceProvider
    //--------------------------------------------------------------------------------

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public object GetService(Type serviceType) => Get(serviceType);

    //--------------------------------------------------------------------------------
    // ObjectFactory
    //--------------------------------------------------------------------------------

    public bool TryResolveFactory(Type type, object? key, out Func<IResolver, object> factory)
    {
        var entry = key is null ? FindFactoryEntry(type) : FindFactoryEntry(type, key);
        factory = entry.Single;
        return entry.CanGet;
    }

    public bool TryResolveFactories(Type type, object? key, out Func<IResolver, object>[] factories)
    {
        var entry = key is null ? FindFactoryEntry(type) : FindFactoryEntry(type, key);
        factories = entry.Multiple;
        return entry.CanGet;
    }

    public bool TryResolveConstant(Type type, object? key, out object? constant)
    {
        var entry = key is null ? FindFactoryEntry(type) : FindFactoryEntry(type, key);
        constant = entry.Constant;
        return constant is not null;
    }

    //--------------------------------------------------------------------------------
    // Resolver
    //--------------------------------------------------------------------------------

    // CanGet

    public bool CanGet<T>() => CanGet(typeof(T));

    public bool CanGet<T>(object? key) => CanGet(typeof(T), key);

    public bool CanGet(Type type) => factoriesCache.TryGetValue(type, out var entry) ? entry.CanGet : HasBinding(type, false, null);

    public bool CanGet(Type type, object? key) => factoriesCacheWithConstraint.TryGetValue(type, key, out var entry) ? entry.CanGet : HasBinding(type, true, key);

    private bool HasBinding(Type type, bool useConstraint, object? key)
    {
        // ReSharper disable InconsistentlySynchronizedField
        var bindings = (table.Get(type) ?? Enumerable.Empty<Binding>())
            .Concat(handlers.SelectMany(h => h.Handle(Components, table, type)));
        // ReSharper restore InconsistentlySynchronizedField
        var filtered = useConstraint
            ? bindings.Where(b => (b.Constraint is not null) && b.Constraint.Match(b.Metadata, key))
            : bindings.Where(static b => b.Constraint is null);
        var optional = false;
        foreach (var binding in filtered)
        {
            if (!binding.Optional)
            {
                return true;
            }

            optional = true;
        }

        return optional && (useConstraint ? FindFactoryEntry(type, key) : FindFactoryEntry(type)).CanGet;
    }

    // TryGet

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryGet<T>([MaybeNullWhen(false)] out T obj)
    {
        var entry = FindFactoryEntry(typeof(T));
        if (entry.CanGet)
        {
            obj = UnsafeCast<T>(entry.Constant ?? entry.Single(this));
            return true;
        }

        obj = default;
        return false;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryGet<T>(object? key, [MaybeNullWhen(false)] out T obj)
    {
        var entry = FindFactoryEntry(typeof(T), key);
        if (entry.CanGet)
        {
            obj = UnsafeCast<T>(entry.Constant ?? entry.Single(this));
            return true;
        }

        obj = default;
        return false;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryGet(Type type, [MaybeNullWhen(false)] out object obj)
    {
        var entry = FindFactoryEntry(type);
        if (entry.CanGet)
        {
            obj = entry.Constant ?? entry.Single(this);
            return true;
        }

        obj = default;
        return false;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryGet(Type type, object? key, [MaybeNullWhen(false)] out object obj)
    {
        var entry = FindFactoryEntry(type, key);
        if (entry.CanGet)
        {
            obj = entry.Constant ?? entry.Single(this);
            return true;
        }

        obj = default;
        return false;
    }

    // Get

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public T Get<T>()
    {
        var entry = FindFactoryEntry(typeof(T));
        return UnsafeCast<T>(entry.Constant ?? entry.Single(this));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public T Get<T>(object? key)
    {
        var entry = FindFactoryEntry(typeof(T), key);
        return UnsafeCast<T>(entry.Constant ?? entry.Single(this));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public object Get(Type type)
    {
        var entry = FindFactoryEntry(type);
        return entry.Constant ?? entry.Single(this);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public object Get(Type type, object? key)
    {
        var entry = FindFactoryEntry(type, key);
        return entry.Constant ?? entry.Single(this);
    }

    // GetAll

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IEnumerable<T> GetAll<T>() => FactoryEnumerable.Create<T>(this, FindFactoryEntry(typeof(T)).Multiple);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IEnumerable<T> GetAll<T>(object? key) => FactoryEnumerable.Create<T>(this, FindFactoryEntry(typeof(T), key).Multiple);

    public IEnumerable<object> GetAll(Type type) => FactoryEnumerable.Create<object>(this, FindFactoryEntry(type).Multiple);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IEnumerable<object> GetAll(Type type, object? key) => FactoryEnumerable.Create<object>(this, FindFactoryEntry(type, key).Multiple);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static T UnsafeCast<T>(object obj)
    {
        if (typeof(T).IsValueType)
        {
            return (T)obj;
        }

        ref var r = ref Unsafe.As<object, T>(ref obj);
        return r;
    }

    //--------------------------------------------------------------------------------
    // Binding
    //--------------------------------------------------------------------------------

    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal FactoryEntry FindFactoryEntry(Type type)
    {
        return factoriesCache.TryGetValue(type, out var entry) ? entry : AddFactoryEntry(this, type);
    }

    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal FactoryEntry FindFactoryEntry(Type type, object? key)
    {
        return factoriesCacheWithConstraint.TryGetValue(type, key, out var entry) ? entry : AddFactoryEntry(this, type, key);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal FactoryEntry FindFactoryEntry(IResolver resolver, Type type)
    {
        return factoriesCache.TryGetValue(type, out var entry) ? entry : AddFactoryEntry(resolver, type);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private FactoryEntry AddFactoryEntry(IResolver resolver, Type type)
    {
        lock (sync)
        {
            if (disposed == 1)
            {
                ThrowHelper.ThrowObjectDisposed();
            }

            if (!factoriesCache.TryGetValue(type, out var entry))
            {
                entry = CreateFactoryEntry(type, false, null, resolver);
                factoriesCache.Add(type, entry);
            }

            return entry;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal FactoryEntry FindFactoryEntry(IResolver resolver, Type type, object? key)
    {
        return factoriesCacheWithConstraint.TryGetValue(type, key, out var entry) ? entry : AddFactoryEntry(resolver, type, key);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private FactoryEntry AddFactoryEntry(IResolver resolver, Type type, object? key)
    {
        lock (sync)
        {
            if (disposed == 1)
            {
                ThrowHelper.ThrowObjectDisposed();
            }

            if (!factoriesCacheWithConstraint.TryGetValue(type, key, out var entry))
            {
                entry = CreateFactoryEntry(type, true, key, resolver);
                factoriesCacheWithConstraint.Add(type, key, entry);
            }

            return entry;
        }
    }

    private FactoryEntry CreateFactoryEntry(Type type, bool useConstraint, object? key, IResolver resolver)
    {
        if (creatingEntries.Exists(x => (x.Type == type) && (x.UseConstraint == useConstraint) && Equals(x.Key, key)))
        {
            throw new InvalidOperationException(
                String.Format(CultureInfo.InvariantCulture, "Circular dependency detected. type = {0}, path = {1}", type, String.Join(" -> ", creatingEntries.Select(static x => x.Type))));
        }

        creatingEntries.Add((type, useConstraint, key));
        try
        {
            var closed = table.Get(type);
            var bindings = (closed ?? Enumerable.Empty<Binding>())
                .Concat(handlers.SelectMany(h => h.Handle(Components, table, type)))
                .OrderBy(static b => b.Order);
            var filtered = useConstraint
                ? bindings.Where(b => (b.Constraint is not null) && b.Constraint.Match(b.Metadata, key))
                : bindings.Where(b => b.Constraint is null);
            List<Binding> bindingList = [];
            List<Func<IResolver, object>> factoryList = [];
            var multipleCount = 0;
            foreach (var binding in filtered)
            {
                // Skip the optional binding that cannot create the instance
                var factory = binding.Provider.CreateFactory(this, binding, useConstraint ? binding.Constraint!.ResolveKey(key) : null);
                if (factory is null)
                {
                    continue;
                }

                var scope = useConstraint && binding.Constraint!.IsMultiKey ? binding.Scope?.Copy(Components) : binding.Scope;

                var scopeResolver = binding.Scope is SingletonScope ? RootScope ?? (IResolver)this : resolver;
                bindingList.Add(binding);
                factoryList.Add(trackDisposables
                    ? CreateTrackedFactory(binding, factory, scope, scopeResolver)
                    : scope is null ? factory : scope.Create(scopeResolver, factory));

                if (IsMultiple(binding, useConstraint))
                {
                    multipleCount++;
                }
            }

            Binding[] targets = [.. bindingList];
            Func<IResolver, object>[] factories = [.. factoryList];

            if (targets.Length == 0)
            {
                return new FactoryEntry(false, null, nullFactory, factories);
            }

            var multiple = factories;
            if (multipleCount != targets.Length)
            {
                multiple = new Func<IResolver, object>[multipleCount];
                var index = 0;
                for (var i = 0; i < targets.Length; i++)
                {
                    if (IsMultiple(targets[i], useConstraint))
                    {
                        multiple[index] = factories[i];
                        index++;
                    }
                }
            }

            var singleIndex = 0;
            var singlePriority = -1;
            for (var i = 0; i < targets.Length; i++)
            {
                var priority = GetPriority(targets[i], closed, useConstraint);
                if (priority >= singlePriority)
                {
                    singleIndex = i;
                    singlePriority = priority;
                }
            }

            return new FactoryEntry(
                true,
                ResolveConstant(targets[singleIndex], factories[singleIndex], resolver),
                factories[singleIndex],
                multiple);
        }
        finally
        {
            creatingEntries.RemoveAt(creatingEntries.Count - 1);
        }
    }

    private static bool IsMultiple(Binding binding, bool useConstraint) =>
        (binding.Provider is not InvalidProvider) && (!useConstraint || !binding.Constraint!.IsMultiKey);

    private static int GetPriority(Binding binding, Binding[]? closed, bool useConstraint)
    {
        var priority = (closed is not null) && (Array.IndexOf(closed, binding) >= 0) ? 2 : 0;
        return useConstraint && binding.Constraint!.IsMultiKey ? priority : priority + 1;
    }

    private static Func<IResolver, object> CreateTrackedFactory(Binding binding, Func<IResolver, object> factory, IScope? scope, IResolver scopeResolver)
    {
        var tracking = binding.Provider.DisposalTracking;
        if ((tracking == DisposalTracking.Never) ||
            ((tracking == DisposalTracking.ByType) && !typeof(IDisposable).IsAssignableFrom(binding.Provider.TargetType)))
        {
            return scope is null ? factory : scope.Create(scopeResolver, factory);
        }

        if (scope is null)
        {
            return new TrackingAdaptor(factory).Resolve;
        }

        if (!scope.TransferDisposal())
        {
            return scope.Create(scopeResolver, factory);
        }

        return scope.Create(scopeResolver, new TrackingAdaptor(factory).Resolve);
    }

    private static object? ResolveConstant(Binding binding, Func<IResolver, object> single, IResolver resolver)
    {
        if (binding.Scope is SingletonScope)
        {
            return single(resolver);
        }

        if ((binding.Scope is null) && (binding.Provider is IConstantSource source))
        {
            return source.Value;
        }

        return null;
    }

    //--------------------------------------------------------------------------------
    // Inject
    //--------------------------------------------------------------------------------

    [RequiresUnreferencedCode("Inject uses the runtime type of the instance, so its properties may be trimmed.")]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Inject(object instance)
    {
        var actions = FindInjectors(instance.GetType());
        foreach (var action in actions)
        {
            action(this, instance);
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Inject<[DynamicallyAccessedMembers(LinkerFlags.Injection)] T>(T instance)
        where T : class
    {
        var actions = FindInjectors<T>();
        foreach (var action in actions)
        {
            action(this, instance);
        }
    }

    [RequiresUnreferencedCode("Inject uses the runtime type of the instance, so its properties may be trimmed.")]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Action<IResolver, object>[] FindInjectors(Type type)
    {
        return injectorsCache.TryGetValue(type, out var actions) ? actions : AddInjectors(type);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal Action<IResolver, object>[] FindInjectors<[DynamicallyAccessedMembers(LinkerFlags.Injection)] T>()
    {
        return injectorsCache.TryGetValue(typeof(T), out var actions) ? actions : AddInjectors(typeof(T));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private Action<IResolver, object>[] AddInjectors([DynamicallyAccessedMembers(LinkerFlags.Injection)] Type type)
    {
        lock (sync)
        {
            if (!injectorsCache.TryGetValue(type, out var actions))
            {
                actions = CreateInjectors(type);
                injectorsCache.Add(type, actions);
            }

            return actions;
        }
    }

    private Action<IResolver, object>[] CreateInjectors([DynamicallyAccessedMembers(LinkerFlags.Injection)] Type type)
    {
        var binding = new Binding(type, null!);
        return injectors
            .Select(x => x.CreateInjector(type, binding))
            .WhereNotNull()
            .ToArray();
    }

    //--------------------------------------------------------------------------------
    // Scope
    //--------------------------------------------------------------------------------

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public SmartChildResolver CreateChildResolver() => new(this);

    //--------------------------------------------------------------------------------
    // Diagnostics
    //--------------------------------------------------------------------------------

    public DiagnosticsInfo Diagnostics
    {
        get
        {
            lock (sync)
            {
                var factoryDiagnostics = factoriesCache.Diagnostics;
                var constraintFactoryDiagnostics = factoriesCacheWithConstraint.Diagnostics;
                var injectorDiagnostics = injectorsCache.Diagnostics;

                return new DiagnosticsInfo(
                    factoryDiagnostics.Count,
                    factoryDiagnostics.Width,
                    factoryDiagnostics.Depth,
                    constraintFactoryDiagnostics.Count,
                    constraintFactoryDiagnostics.Width,
                    constraintFactoryDiagnostics.Depth,
                    injectorDiagnostics.Count,
                    injectorDiagnostics.Width,
                    injectorDiagnostics.Depth);
            }
        }
    }

    public sealed class DiagnosticsInfo
    {
        public int FactoryCacheCount { get; }

        public int FactoryCacheWidth { get; }

        public int FactoryCacheDepth { get; }

        public int ConstraintFactoryCacheCount { get; }

        public int ConstraintFactoryCacheWidth { get; }

        public int ConstraintFactoryCacheDepth { get; }

        public int InjectorCacheCount { get; }

        public int InjectorCacheWidth { get; }

        public int InjectorCacheDepth { get; }

        public DiagnosticsInfo(
            int factoryCacheCount,
            int factoryCacheWidth,
            int factoryCacheDepth,
            int constraintFactoryCacheCount,
            int constraintFactoryCacheWidth,
            int constraintFactoryCacheDepth,
            int injectorCacheCount,
            int injectorCacheWidth,
            int injectorCacheDepth)
        {
            FactoryCacheCount = factoryCacheCount;
            FactoryCacheWidth = factoryCacheWidth;
            FactoryCacheDepth = factoryCacheDepth;
            ConstraintFactoryCacheCount = constraintFactoryCacheCount;
            ConstraintFactoryCacheWidth = constraintFactoryCacheWidth;
            ConstraintFactoryCacheDepth = constraintFactoryCacheDepth;
            InjectorCacheCount = injectorCacheCount;
            InjectorCacheWidth = injectorCacheWidth;
            InjectorCacheDepth = injectorCacheDepth;
        }
    }

    private sealed class TrackingAdaptor : IFactoryWrapper
    {
        public Func<IResolver, object> Factory { get; }

        public TrackingAdaptor(Func<IResolver, object> factory)
        {
            Factory = factory;
        }

        public object Resolve(IResolver resolver)
        {
            var instance = Factory(resolver);
            if ((instance is IDisposable disposable) && !ReferenceEquals(instance, resolver) && (resolver is IDisposableTracker tracker))
            {
                tracker.TrackDisposable(disposable);
            }

            return instance;
        }
    }
}
#pragma warning restore CA1034
