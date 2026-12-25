namespace Smart.Resolver.Scopes;

using Smart.ComponentModel;
using Smart.Resolver.Components;

public sealed class ContainerScope : IScope
{
    private readonly int index;

    public ContainerScope(ComponentContainer components)
    {
        index = components.Get<ContainerIndexManager>().Acquire();
    }

    public bool TransferDisposal() => false;

    public IScope Copy(ComponentContainer components)
    {
        return new ContainerScope(components);
    }

    public Func<IResolver, object> Create(IResolver resolver, Func<IResolver, object> factory)
    {
        var adaptor = new ContainerAdaptor(index, factory);
        return adaptor.Resolve;
    }

    private sealed class ContainerAdaptor : IFactoryWrapper
    {
        private readonly int index;

        public Func<IResolver, object> Factory { get; }

        public ContainerAdaptor(int index, Func<IResolver, object> factory)
        {
            this.index = index;
            Factory = factory;
        }

        public object Resolve(IResolver resolver)
        {
            if (resolver is IContainer container)
            {
                return container.Slot.GetOrCreate(index, resolver, Factory);
            }

            return Factory(resolver);
        }
    }
}
