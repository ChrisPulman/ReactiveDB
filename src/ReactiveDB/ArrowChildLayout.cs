// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Describes the child fields and physical layout of a nested Arrow field.</summary>
internal sealed class ArrowChildLayout : IEquatable<ArrowChildLayout>
{
    /// <summary>The Arrow type tag for a struct.</summary>
    private const byte StructKind = 13;

    /// <summary>The Arrow type tag for a fixed-size list.</summary>
    private const byte FixedSizeListKind = 16;

    /// <summary>The number of buffers in a struct or fixed-size list.</summary>
    private const int ValidityBufferCount = 1;

    /// <summary>The number of buffers in a variable-size list.</summary>
    private const int ListBufferCount = 2;

    /// <summary>Initializes a new instance of the <see cref="ArrowChildLayout"/> class.</summary>
    /// <param name="kind">The Arrow type tag.</param>
    /// <param name="size">The fixed list size, or zero for other layouts.</param>
    /// <param name="children">The child fields in schema order.</param>
    internal ArrowChildLayout(byte kind, int size, ArrowIpcField[] children)
    {
        Kind = kind;
        Size = size;
        Children = children;
        var nodes = 1;
        var buffers = kind switch
        {
            ArrowIpc.RunEndType => 0,
            ArrowIpc.UnionType => size == 0 ? ValidityBufferCount : ListBufferCount,
            StructKind or FixedSizeListKind => ValidityBufferCount,
            _ => ListBufferCount,
        };
        if (kind is ArrowIpc.ListViewType or ArrowIpc.LargeListViewType)
        {
            buffers++;
        }

        var depth = 0;
        var viewCount = 0;
        foreach (var child in children)
        {
            nodes += child.NodeCount;
            buffers += child.BufferCount;
            viewCount += child.ViewCount;
            depth = Math.Max(depth, child.Nested?.Depth ?? 0);
        }

        Nodes = nodes;
        Buffers = buffers;
        ViewCount = viewCount;
        Depth = 1 + depth;
    }

    /// <summary>Gets whether the map producer declares sorted keys.</summary>
    internal bool KeysSorted { get; init; }

    /// <summary>Gets the schema type codes for union children.</summary>
    internal int[] UnionTypeIds { get; init; } = [];

    /// <summary>Gets the Arrow type tag.</summary>
    internal byte Kind { get; }

    /// <summary>Gets the fixed list size.</summary>
    internal int Size { get; }

    /// <summary>Gets the child fields in schema order.</summary>
    internal ArrowIpcField[] Children { get; }

    /// <summary>Gets the number of field nodes in this layout and its descendants.</summary>
    internal int Nodes { get; }

    /// <summary>Gets the number of body buffers in this layout and its descendants.</summary>
    internal int Buffers { get; }

    /// <summary>Gets the number of binary or UTF-8 view fields among the descendants.</summary>
    internal int ViewCount { get; }

    /// <summary>Gets the maximum number of nested layouts along any path.</summary>
    internal int Depth { get; }

    /// <inheritdoc/>
    public bool Equals(ArrowChildLayout? other) =>
        other is not null && Kind == other.Kind && KeysSorted == other.KeysSorted && Size == other.Size
        && UnionTypeIds.AsSpan().SequenceEqual(other.UnionTypeIds) && Children.AsSpan().SequenceEqual(other.Children);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is ArrowChildLayout other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        HashCode hash = default;
        hash.Add(Kind);
        hash.Add(Size);
        hash.Add(KeysSorted);
        foreach (var typeId in UnionTypeIds)
        {
            hash.Add(typeId);
        }

        foreach (var child in Children)
        {
            hash.Add(child);
        }

        return hash.ToHashCode();
    }
}
