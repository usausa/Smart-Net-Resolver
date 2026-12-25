namespace Smart.Resolver.Components;

public sealed class ContainerIndexManager
{
    private int index = -1;

    public int Acquire() => Interlocked.Increment(ref index);
}
