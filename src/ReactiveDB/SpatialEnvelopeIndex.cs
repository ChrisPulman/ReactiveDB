// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>An immutable packed hierarchy over unique keyed envelopes.</summary>
/// <typeparam name="TKey">The key type.</typeparam>
[System.Diagnostics.DebuggerDisplay("Count = {Count}")]
public sealed class SpatialEnvelopeIndex<TKey>
    where TKey : notnull
{
    /// <summary>Binary branching factor.</summary>
    private const int Branches = 2;

    /// <summary>Packed entries.</summary>
    private readonly KeyValuePair<TKey, SpatialEnvelope>[] _entries;

    /// <summary>Internal and leaf bounds.</summary>
    private readonly SpatialEnvelope[] _bounds;

    /// <summary>Initializes a new instance of the <see cref="SpatialEnvelopeIndex{TKey}"/> class.</summary>
    /// <param name="source">Unique keyed envelopes.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <exception cref="ArgumentException">A key repeats.</exception>
    public SpatialEnvelopeIndex(IEnumerable<KeyValuePair<TKey, SpatialEnvelope>> source, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(source);
        var keys = new Dictionary<TKey, int>();
        var items = new List<KeyValuePair<TKey, SpatialEnvelope>>();
        foreach (var item in source)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ArgumentNullException.ThrowIfNull(item.Key);
            if (!keys.TryAdd(item.Key, items.Count))
            {
                throw new ArgumentException("Envelope keys must be unique.", nameof(source));
            }

            items.Add(item);
        }

        cancellationToken.ThrowIfCancellationRequested();
        _entries = items.ToArray();
        Array.Sort(_entries, (left, right) =>
        {
            var comparison = left.Value.MinX.CompareTo(right.Value.MinX);
            return comparison != 0 ? comparison : keys[left.Key].CompareTo(keys[right.Key]);
        });
        _bounds = new SpatialEnvelope[checked(_entries.Length * Branches)];
        for (var i = 0; i < _entries.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _bounds[_entries.Length + i] = _entries[i].Value;
        }

        for (var i = _entries.Length - 1; i > 0; i--)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var left = _bounds[i * Branches];
            var right = _bounds[(i * Branches) + 1];
            _bounds[i] = new(Math.Min(left.MinX, right.MinX), Math.Min(left.MinY, right.MinY), Math.Max(left.MaxX, right.MaxX), Math.Max(left.MaxY, right.MaxY));
        }
    }

    /// <summary>Gets the snapshot entry count.</summary>
    public int Count => _entries.Length;

    /// <summary>Returns matching keys in stable horizontal packing order, including boundary contacts.</summary>
    /// <param name="query">Query envelope.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Matching keys in packing order.</returns>
    public IReadOnlyList<TKey> Search(SpatialEnvelope query, CancellationToken cancellationToken)
    {
        var matches = new List<int>();
        SearchIndices(query, matches, cancellationToken);
        var result = new TKey[matches.Count];
        for (var i = 0; i < result.Length; i++)
        {
            result[i] = KeyAt(matches[i]);
        }

        return result;
    }

    /// <summary>Reads a key by its position in this immutable snapshot.</summary>
    /// <param name="index">Packed entry position.</param>
    /// <returns>The matching key.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal TKey KeyAt(int index) => _entries[index].Key;

    /// <summary>Replaces the caller's candidate positions with matches in packing order.</summary>
    /// <param name="query">Query envelope.</param>
    /// <param name="matches">Scratch storage owned by the current enumeration.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    internal void SearchIndices(SpatialEnvelope query, List<int> matches, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        matches.Clear();
        if (_entries.Length != 0)
        {
            Visit(1);
        }

        matches.Sort();

        void Visit(int node)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!_bounds[node].Intersects(query))
            {
                return;
            }

            if (node >= _entries.Length)
            {
                matches.Add(node - _entries.Length);
                return;
            }

            Visit(node * Branches);
            Visit((node * Branches) + 1);
        }
    }
}
