// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;
using Records = System.Collections.Immutable.ImmutableDictionary<object, ReactiveDB.SqlRecord>;

namespace ReactiveDB;

/// <summary>Groups the rows of one vector column by distinct vector and links the vectors in a graph.</summary>
internal sealed class SqlVectorNodes : ISqlMethodStructure
{
    /// <summary>Bytes of one row key and its node reference.</summary>
    private const int RowBytes = 40;

    /// <summary>Row keys in key order.</summary>
    private readonly object[] _keys;

    /// <summary>Row keys of each distinct vector in key order.</summary>
    private readonly List<object>[] _members;

    /// <summary>Initializes a new instance of the <see cref="SqlVectorNodes"/> class.</summary>
    /// <param name="rows">Table rows.</param>
    /// <param name="read">Reads and validates the vector of a row.</param>
    /// <param name="options">Graph parameters.</param>
    /// <param name="token">Cancellation token.</param>
    internal SqlVectorNodes(Records rows, Func<SqlRecord, float[]?> read, SqlVectorOptions options, CancellationToken token)
    {
        var entries = new List<(object Key, float[] Vector)>();
        foreach (var row in rows.Values)
        {
            token.ThrowIfCancellationRequested();
            if (read(row) is { } vector)
            {
                entries.Add((row.Key, vector));
            }
        }

        entries.Sort(static (left, right) => CompareKeys(left.Key, right.Key));
        var nodes = new Dictionary<float[], List<object>>(VectorContent.Instance);
        var vectors = new List<float[]>();
        var members = new List<List<object>>();
        foreach (var (key, vector) in entries)
        {
            token.ThrowIfCancellationRequested();
            if (!nodes.TryGetValue(vector, out var group))
            {
                group = [];
                nodes.Add(vector, group);
                vectors.Add(vector);
                members.Add(group);
            }

            group.Add(key);
        }

        _keys = [.. entries.ConvertAll(static entry => entry.Key)];
        _members = [.. members];
        Graph = new([.. vectors], options, token);
        var width = vectors.Count == 0 ? 0 : vectors[0].Length;
        EstimatedBytes = (vectors.Count * (long)width * sizeof(float)) + (Graph.LinkSlots * sizeof(int)) + (Count * RowBytes);
    }

    /// <inheritdoc/>
    public long Count => _keys.Length;

    /// <inheritdoc/>
    public long EstimatedBytes { get; }

    /// <summary>Gets the graph over distinct vectors.</summary>
    internal SqlVectorGraph Graph { get; }

    /// <summary>Orders row keys, with composite keys compared part by part.</summary>
    /// <param name="left">First key.</param>
    /// <param name="right">Second key.</param>
    /// <returns>Relative order.</returns>
    internal static int CompareKeys(object left, object right)
    {
        if (left is not SqlCompositeKey first || right is not SqlCompositeKey second)
        {
            return SqlComparison.Compare(left, right);
        }

        var order = 0;
        for (var index = 0; index < first.Parts.Length && order == 0; index++)
        {
            order = SqlComparison.Compare(first.Parts[index], second.Parts[index]);
        }

        return order;
    }

    /// <summary>Tests whether a row was indexed when the structure was built.</summary>
    /// <param name="key">Row key.</param>
    /// <returns>Whether the structure contains the key.</returns>
    internal bool Contains(object key) => Array.BinarySearch(_keys, key, Comparer<object>.Create(CompareKeys)) >= 0;

    /// <summary>Gets the rows of one distinct vector.</summary>
    /// <param name="node">Graph node.</param>
    /// <returns>Row keys in key order.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal List<object> Members(int node) => _members[node];

    /// <summary>Compares vectors by their component bits.</summary>
    private sealed class VectorContent : IEqualityComparer<float[]>
    {
        /// <summary>Gets the shared comparer.</summary>
        internal static VectorContent Instance { get; } = new();

        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public bool Equals(float[]? x, float[]? y) => x.AsSpan().SequenceEqual(y);

        /// <inheritdoc/>
        public int GetHashCode(float[] obj)
        {
            HashCode hash = default;
            hash.AddBytes(MemoryMarshal.AsBytes(obj.AsSpan()));
            return hash.ToHashCode();
        }
    }
}
