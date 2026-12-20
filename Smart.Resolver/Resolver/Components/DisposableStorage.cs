namespace Smart.Resolver.Components;

public sealed class DisposableStorage : IDisposable
{
    private readonly List<IDisposable> disposables = [];

    public void Add(IDisposable disposable)
    {
        disposables.Add(disposable);
    }

    public void Dispose()
    {
        for (var i = disposables.Count - 1; i >= 0; i--)
        {
            disposables[i].Dispose();
        }

        disposables.Clear();
    }
}
