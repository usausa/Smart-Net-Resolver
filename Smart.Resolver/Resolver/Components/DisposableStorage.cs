namespace Smart.Resolver.Components;

using Smart.Resolver.Internal;

public sealed class DisposableStorage : IDisposable
{
    private readonly List<IDisposable?> disposables = [];

    public void Add(IDisposable disposable)
    {
        disposables.Add(disposable);
    }

    public void Dispose()
    {
        DisposableHelper.DisposeAll(disposables);
    }
}
