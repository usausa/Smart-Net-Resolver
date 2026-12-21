namespace Smart.Resolver.Components;

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

using Smart.Resolver.Internal;

internal sealed class ContainerSlot
{
    public static readonly ContainerSlot Disposed = new(true);

    private readonly Lock sync = new();

    private readonly bool isDisposed;

    private object?[] entries;

    private List<IDisposable?>? disposables;

    private List<IDisposable?>? entryDisposables;

    public ContainerSlot()
    {
        entries = new object?[8];
    }

    private ContainerSlot(bool isDisposed)
    {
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
                var obj = Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(entriesLocal), index);
                if (obj is null)
                {
                    obj = factory(resolver);
                    entries[index] = obj;
                    AddEntryDisposable(obj);
                }

                return obj;
            }
            else
            {
                if (isDisposed)
                {
                    ThrowHelper.ThrowObjectDisposed();
                }

                Grow(index);

                var obj = factory(resolver);
                entries[index] = obj;
                AddEntryDisposable(obj);

                return obj;
            }
        }
    }

    private void Grow(int index)
    {
        var newEntries = new object?[((index >> 3) << 3) + 8];
        entries.AsSpan().CopyTo(newEntries);
        entries = newEntries;
    }

    private void AddEntryDisposable(object obj)
    {
        if (obj is IDisposable disposable)
        {
            entryDisposables ??= [];
            entryDisposables.Add(disposable);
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
            }
        }
    }
}
