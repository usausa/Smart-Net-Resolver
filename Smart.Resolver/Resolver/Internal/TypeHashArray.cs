namespace Smart.Resolver.Internal;

using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Runtime.CompilerServices;

[DebuggerDisplay("{" + nameof(Diagnostics) + "}")]
internal sealed class TypeHashArray<T>
{
    private const int Factor = 3;

    private static readonly Node EmptyNode = new(typeof(EmptyKey), default!);

    private readonly int initialSize;

    private volatile Node[] nodes;

    private int depth;

    private int count;

    public TypeHashArray(int initialSize)
    {
        this.initialSize = initialSize;
        nodes = CreateInitialTable();
    }

    //--------------------------------------------------------------------------------
    // Private
    //--------------------------------------------------------------------------------

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static int TypeHash(Type type) => (int)(type.TypeHandle.Value >> 4);

    private static int CalculateDepth(Node node)
    {
        var length = 1;
        var next = node.Next;
        while (next is not null)
        {
            length++;
            next = next.Next;
        }

        return length;
    }

    private static int CalculateDepth(Node[] targetNodes)
    {
        var depth = 0;

        // ReSharper disable once ForCanBeConvertedToForeach
        for (var i = 0; i < targetNodes.Length; i++)
        {
            var node = targetNodes[i];
            if (node != EmptyNode)
            {
                depth = Math.Max(CalculateDepth(node), depth);
            }
        }

        return depth;
    }

    private static int CalculateCount(Node[] targetNodes)
    {
        var count = 0;
        // ReSharper disable once ForCanBeConvertedToForeach
        for (var i = 0; i < targetNodes.Length; i++)
        {
            var node = targetNodes[i];
            if (node != EmptyNode)
            {
                do
                {
                    count++;
                    node = node.Next;
                }
                while (node is not null);
            }
        }

        return count;
    }

    private static int CalculateSize(int requestSize)
    {
        return (int)BitOperations.RoundUpToPowerOf2((uint)requestSize);
    }

    private static Node FindLastNode(Node node)
    {
        while (node.Next is not null)
        {
            node = node.Next;
        }

        return node;
    }

    private static void UpdateLink(ref Node node, Node addNode)
    {
        if (node == EmptyNode)
        {
            Volatile.Write(ref node, addNode);
        }
        else
        {
            var last = FindLastNode(node);
            Volatile.Write(ref last.Next, addNode);
        }
    }

    private static void RelocateNodes(Node[] newNodes, Node[] oldNodes, int count)
    {
        var remaining = count;
        for (var i = 0; (i < oldNodes.Length) && (remaining > 0); i++)
        {
            var current = oldNodes[i];
            if (current == EmptyNode)
            {
                continue;
            }

            do
            {
                UpdateLink(ref newNodes[TypeHash(current.Type) & (newNodes.Length - 1)], new Node(current.Type, current.Value));

                current = current.Next;
                remaining--;
            }
            while (current is not null);
        }
    }

    private Node[] CreateInitialTable()
    {
        var newNodes = new Node[CalculateSize(initialSize)];
        newNodes.AsSpan().Fill(EmptyNode);
        return newNodes;
    }

    private void AddNode(Node node)
    {
        var currentNodes = nodes;

        var requestSize = Math.Max(initialSize, (count + 1) * Factor);
        var size = CalculateSize(requestSize);
        if (size > currentNodes.Length)
        {
            var newNodes = new Node[size];
            newNodes.AsSpan().Fill(EmptyNode);

            RelocateNodes(newNodes, currentNodes, count);

            UpdateLink(ref newNodes[TypeHash(node.Type) & (newNodes.Length - 1)], node);

            nodes = newNodes;
            depth = CalculateDepth(newNodes);
            count = CalculateCount(newNodes);
        }
        else
        {
            var hash = TypeHash(node.Type);

            UpdateLink(ref currentNodes[hash & (currentNodes.Length - 1)], node);

            depth = Math.Max(CalculateDepth(currentNodes[hash & (currentNodes.Length - 1)]), depth);
            count++;
        }
    }

    //--------------------------------------------------------------------------------
    // Public
    //--------------------------------------------------------------------------------

    public DiagnosticsInfo Diagnostics => new(nodes.Length, depth, count);

    [SkipLocalsInit]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool TryGetValue(Type type, [MaybeNullWhen(false)] out T value)
    {
        var temp = nodes;
        var hash = TypeHash(type);
        var node = temp[hash & (temp.Length - 1)];
        do
        {
            if (node.Type == type)
            {
                value = node.Value;
                return true;
            }
            node = node.Next;
        }
        while (node is not null);

        value = default;
        return false;
    }

    public void Add(Type type, T value) => AddNode(new Node(type, value));

    public void Clear()
    {
        nodes = CreateInitialTable();
        depth = 0;
        count = 0;
    }

    //--------------------------------------------------------------------------------
    // Inner
    //--------------------------------------------------------------------------------

#pragma warning disable CA1812
    private sealed class EmptyKey;
#pragma warning restore CA1812

#pragma warning disable SA1401
    private sealed class Node
    {
        public readonly Type Type;

        public readonly T Value;

        public Node? Next;

        public Node(Type type, T value)
        {
            Type = type;
            Value = value;
        }
    }
#pragma warning restore SA1401

    //--------------------------------------------------------------------------------
    // Diagnostics
    //--------------------------------------------------------------------------------

    public sealed class DiagnosticsInfo
    {
        public int Width { get; }

        public int Depth { get; }

        public int Count { get; }

        public DiagnosticsInfo(int width, int depth, int count)
        {
            Width = width;
            Depth = depth;
            Count = count;
        }

        public override string ToString() => $"Count={Count}, Width={Width}, Depth={Depth}";
    }
}
