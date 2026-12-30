namespace Smart.Resolver.Providers;

using System.Runtime.ExceptionServices;

using Smart.Resolver.Bindings;

internal sealed class InvalidProvider : IProvider
{
    private readonly ExceptionDispatchInfo exception;

    public Type TargetType { get; }

    public DisposalTracking DisposalTracking => DisposalTracking.Never;

    public InvalidProvider(Type type, Exception exception)
    {
        TargetType = type;
        this.exception = ExceptionDispatchInfo.Capture(exception);
    }

    public Func<IResolver, object> CreateFactory(IKernel kernel, Binding binding, object? key) => _ =>
    {
        exception.Throw();
        return null;
    };
}
