namespace Smart.Resolver.Components;

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

using Smart.Resolver.Internal;

internal sealed class ContainerSlot
{
    public static readonly ContainerSlot Disposed = new(true);

    private readonly Lock sync;

    private bool isDisposed;

    private object?[] entries;

    private bool[]? nullEntries;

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
        entries = new object?[8];
        disposables = [];
        entryDisposables = disposables;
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
            if ((uint)index >= (uint)entriesLocal.Length)
            {
                entriesLocal = Grow(index);
            }

            var obj = Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(entriesLocal), index);
            if (obj is null)
            {
                if ((nullEntries is not null) && ((uint)index < (uint)nullEntries.Length) && nullEntries[index])
                {
                    return null!;
                }

                obj = factory(resolver);
                entries[index] = obj;
                AddEntryDisposable(index, obj);
            }

            return obj;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private object?[] Grow(int index)
    {
        if (isDisposed)
        {
            ThrowHelper.ThrowObjectDisposed();
        }

        var newEntries = new object?[((index >> 3) << 3) + 8];
        entries.AsSpan().CopyTo(newEntries);
        entries = newEntries;
        return newEntries;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private void AddNullIndex(int index)
    {
        if ((nullEntries is null) || (nullEntries.Length < entries.Length))
        {
            Array.Resize(ref nullEntries, entries.Length);
        }

        nullEntries[index] = true;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void AddEntryDisposable(int index, object? obj)
    {
        if (obj is IDisposable disposable)
        {
            entryDisposables ??= [];
            entryDisposables.Add(disposable);
        }
        else if (obj is null)
        {
            AddNullIndex(index);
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
                nullEntries?.AsSpan().Clear();
            }
        }
    }

    public void ClearRoot()
    {
        List<IDisposable?>? list;
        lock (sync)
        {
            list = disposables;
            disposables = null;
            entryDisposables = null;
            entries = [];
            isDisposed = true;
        }

        if (list is not null)
        {
            DisposableHelper.DisposeDistinct(list);
        }
    }
}
