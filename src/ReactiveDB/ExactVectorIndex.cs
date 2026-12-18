// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>An immutable exact nearest-neighbor reference implementation.</summary>
/// <typeparam name="TKey">Key type.</typeparam>
internal sealed class ExactVectorIndex<TKey>
    where TKey : notnull
{
    /// <summary>Owned vector snapshots.</summary>
    private readonly KeyValuePair<TKey, float[]>[] _entries;

    /// <summary>Required dimension.</summary>
    private readonly int _dimension;

    /// <summary>Initializes a new instance of the <see cref="ExactVectorIndex{TKey}"/> class.</summary>
    /// <param name="vectors">Keyed vectors.</param>
    /// <param name="dimension">Positive dimension.</param>
    /// <exception cref="ArgumentException">Invalid vector or arguments.</exception>
    /// <exception cref="ArgumentNullException">Null argument.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Invalid bound or metric.</exception>
    internal ExactVectorIndex(IEnumerable<KeyValuePair<TKey, float[]>> vectors, int dimension)
    {
        _entries = Capture(vectors, dimension, CancellationToken.None);
        _dimension = dimension;
    }

    /// <summary>Creates a validated snapshot shared by the exact and graph index implementations.</summary>
    /// <param name="vectors">Source entries.</param>
    /// <param name="dimension">Required vector dimension.</param>
    /// <param name="cancellationToken">Cancels enumeration.</param>
    /// <returns>Owned vectors in input order.</returns>
    /// <exception cref="ArgumentException">Invalid vector or duplicate key.</exception>
    /// <exception cref="ArgumentNullException">Null input.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Invalid dimension.</exception>
    /// <exception cref="OperationCanceledException">Cancellation requested.</exception>
    internal static KeyValuePair<TKey, float[]>[] Capture(IEnumerable<KeyValuePair<TKey, float[]>> vectors, int dimension, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(vectors);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(dimension);
        var keys = new HashSet<TKey>();
        var snapshot = new List<KeyValuePair<TKey, float[]>>();
        foreach (var entry in vectors)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ArgumentNullException.ThrowIfNull(entry.Key);
            ExactVectorDistance.Validate(entry.Value, dimension);
            if (!keys.Add(entry.Key))
            {
                throw new ArgumentException("Duplicate vector key.", nameof(vectors));
            }

            snapshot.Add(new(entry.Key, (float[])entry.Value.Clone()));
        }

        return snapshot.ToArray();
    }

    /// <summary>Returns the nearest accepted vectors with stable insertion-order ties.</summary>
    /// <param name="query">Query vector.</param>
    /// <param name="k">Positive result limit.</param>
    /// <param name="metric">Ranking metric.</param>
    /// <param name="filter">Key predicate evaluated before ranking.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Ascending distances.</returns>
    /// <exception cref="ArgumentException">Invalid vector or arguments.</exception>
    /// <exception cref="ArgumentNullException">Null argument.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Invalid bound or metric.</exception>
    internal VectorSearchHit<TKey>[] Search(float[] query, int k, VectorSearchMetric metric, Func<TKey, bool> filter, CancellationToken cancellationToken)
    {
        ExactVectorDistance.Validate(query, _dimension);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(k);
        ArgumentNullException.ThrowIfNull(filter);
        if (!Enum.IsDefined(metric))
        {
            throw new ArgumentOutOfRangeException(nameof(metric));
        }

        cancellationToken.ThrowIfCancellationRequested();
        var heap = new PriorityQueue<VectorSearchHit<TKey>, (double Distance, int Order)>();
        for (var order = 0; order < _entries.Length; order++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var entry = _entries[order];
            if (!filter(entry.Key))
            {
                continue;
            }

            var distance = ExactVectorDistance.Measure(query, entry.Value, metric);
            heap.Enqueue(new(entry.Key, distance), (-distance, -order));
            if (heap.Count > k)
            {
                _ = heap.Dequeue();
            }
        }

        var result = new VectorSearchHit<TKey>[heap.Count];
        for (var index = result.Length - 1; index >= 0; index--)
        {
            result[index] = heap.Dequeue();
        }

        return result;
    }
}
