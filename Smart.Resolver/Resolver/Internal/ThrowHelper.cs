namespace Smart.Resolver.Internal;

using System.Diagnostics.CodeAnalysis;

internal static class ThrowHelper
{
    [DoesNotReturn]
    public static void ThrowObjectDisposed() =>
        throw new ObjectDisposedException(nameof(IResolver));
}
