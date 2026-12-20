namespace Smart.Resolver.Scopes;

using Smart.ComponentModel;
using Smart.Resolver.Components;
using Smart.Resolver.Providers;

public sealed class SingletonScope : IScope, IDisposable
{
    private readonly ComponentContainer container;

    private object? value;

    private Func<IResolver, object>? objectFactory;

    private bool disposalTransferred;

    public SingletonScope(ComponentContainer components)
    {
        container = components;
    }

    public void Dispose()
    {
        if (!disposalTransferred)
        {
            (value as IDisposable)?.Dispose();
        }
    }

    public bool TransferDisposal()
    {
        disposalTransferred = true;
        return true;
    }

    public IScope Copy(ComponentContainer components)
    {
        return new SingletonScope(components);
    }

    public Func<IResolver, object> Create(IResolver resolver, Func<IResolver, object> factory)
    {
        if (objectFactory is null)
        {
            value = factory(resolver);
            container.Get<DisposableStorage>().Add(this);
            var holder = new SingletonHolder(value);
            objectFactory = holder.Resolve;
        }

        return objectFactory;
    }

    private sealed class SingletonHolder : IConstantSource
    {
        private readonly object value;

        object IConstantSource.Value => value;

        public SingletonHolder(object value)
        {
            this.value = value;
        }

#pragma warning disable IDE0060
        public object Resolve(IResolver resolver) => value;
#pragma warning restore IDE0060
    }
}
