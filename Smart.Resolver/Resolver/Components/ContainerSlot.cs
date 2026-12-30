namespace Smart.Resolver.Components;

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

using Smart.Resolver.Internal;

internal sealed class ContainerSlot
{
    public static readonly ContainerSlot Disposed = new(true);

    private readonly Lock sync;

    private readonly bool isRoot;

    private bool isDisposed;

    private object?[] entries;

    private HashSet<int>? nullIndexes;

    private List<IDisposable?>? disposables;

    private List<IDisposable?>? entryDisposables;

    public ContainerSlot()
    {
        sync = new Lock();
        entries = new object?[8];
    }

    public ContainerSlot(Lock sync)
    {
        this.sync = sync;
        isRoot = true;
        entries = new object?[8];
    }

    private ContainerSlot(bool isDisposed)
    {
        sync = new Lock();
        this.isDisposed = isDisposed;
        entries = [];
    }

    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.AggressiveInlining | MethodImplOptions.AggressiveOptimization)]
    public object GetOrCreate(int index, IResolver resolver, Func<IResolver, object> factory)
    {
        lock (sync)
        {
            var entriesLocal = entries;
            if ((uint)index < (uint)entriesLocal.Length)
            {
                return Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(entriesLocal), index) ?? Create(index, resolver, factory);
            }
            else
            {
                if (isDisposed)
                {
                    ThrowHelper.ThrowObjectDisposed();
                }

                Grow(index);

                return Create(index, resolver, factory);
            }
        }
    }

    private void Grow(int index)
    {
        var newEntries = new object?[((index >> 3) << 3) + 8];
        entries.AsSpan().CopyTo(newEntries);
        entries = newEntries;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private object Create(int index, IResolver resolver, Func<IResolver, object?> factory)
    {
        if ((nullIndexes is not null) && nullIndexes.Contains(index))
        {
            return null!;
        }

        var obj = factory(resolver);
        if (obj is null)
        {
            nullIndexes ??= [];
            nullIndexes.Add(index);
            return null!;
        }

        entries[index] = obj;
        AddEntryDisposable(obj);
        return obj;
    }

    private void AddEntryDisposable(object obj)
    {
        if (obj is IDisposable disposable)
        {
            if (isRoot)
            {
                disposables ??= [];
                disposables.Add(disposable);
            }
            else
            {
                entryDisposables ??= [];
                entryDisposables.Add(disposable);
            }
        }
    }

    public void AddDisposable(IDisposable disposable)
    {
        lock (sync)
        {
            if (disposables is null)
            {
                if (isDisposed)
                {
                    ThrowHelper.ThrowObjectDisposed();
                }

                disposables = [];
            }

            disposables.Add(disposable);
        }
    }

    public void Clear()
    {
        if (isRoot)
        {
            ClearRoot();
            return;
        }

        lock (sync)
        {
            try
            {
                // Reverse creation order, before container-scoped instances
                DisposableHelper.DisposeDistinct(disposables, entryDisposables);
            }
            finally
            {
                entries.AsSpan().Clear();
                nullIndexes?.Clear();
            }
        }
    }

    private void ClearRoot()
    {
        List<IDisposable?>? list;
        lock (sync)
        {
            list = disposables;
            disposables = null;
            entries = [];
            isDisposed = true;
        }

        if (list is not null)
        {
            DisposableHelper.DisposeDistinct(list);
        }
    }
}
