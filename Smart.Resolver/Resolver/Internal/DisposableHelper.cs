namespace Smart.Resolver.Internal;

using System.Runtime.InteropServices;

internal static class DisposableHelper
{
    private const int MaxLinearDeduplicateCount = 64;

    public static void DisposeDistinct(List<IDisposable?>? first, List<IDisposable?>? second)
    {
        if (first is null)
        {
            if (second is not null)
            {
                DisposeDistinct(second);
            }

            return;
        }

        try
        {
            DisposeDistinct(first);
        }
        finally
        {
            if (second is not null)
            {
                DisposeDistinct(second);
            }
        }
    }

    public static void DisposeDistinct(List<IDisposable?> list)
    {
        if (list.Count > 1)
        {
            Deduplicate(CollectionsMarshal.AsSpan(list));
        }

        DisposeAll(list);
    }

    public static void DisposeAll(List<IDisposable?> list)
    {
        var i = list.Count - 1;
        try
        {
            for (; i >= 0; i--)
            {
                list[i]?.Dispose();
            }
        }
        finally
        {
            if (i >= 0)
            {
                DisposeRemaining(list, i - 1);
            }
            else
            {
                list.Clear();
            }
        }
    }

    private static void DisposeRemaining(List<IDisposable?> list, int index)
    {
        try
        {
            DisposeFrom(list, index);
        }
        finally
        {
            list.Clear();
        }
    }

    private static void DisposeFrom(List<IDisposable?> list, int index)
    {
        var i = index;
        try
        {
            for (; i >= 0; i--)
            {
                list[i]?.Dispose();
            }
        }
        finally
        {
            if (i >= 0)
            {
                DisposeFrom(list, i - 1);
            }
        }
    }

    private static void Deduplicate(Span<IDisposable?> span)
    {
        if (span.Length > MaxLinearDeduplicateCount)
        {
            var seen = new HashSet<object>(span.Length, ReferenceEqualityComparer.Instance);
            for (var i = 0; i < span.Length; i++)
            {
                var disposable = span[i];
                if ((disposable is not null) && !seen.Add(disposable))
                {
                    span[i] = null;
                }
            }
        }
        else
        {
            for (var i = 0; i < span.Length; i++)
            {
                var disposable = span[i];
                if (disposable is null)
                {
                    continue;
                }

                for (var j = i + 1; j < span.Length; j++)
                {
                    if (ReferenceEquals(disposable, span[j]))
                    {
                        span[j] = null;
                    }
                }
            }
        }
    }
}
