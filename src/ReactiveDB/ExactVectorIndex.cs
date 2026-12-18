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
        ArgumentNullException.ThrowIfNull(vectors);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(dimension);
        _dimension = dimension;
        var keys = new HashSet<TKey>();
        var snapshot = new List<KeyValuePair<TKey, float[]>>();
        foreach (var entry in vectors)
        {
            ArgumentNullException.ThrowIfNull(entry.Key);
            Validate(entry.Value);
            if (!keys.Add(entry.Key))
            {
                throw new ArgumentException("Duplicate vector key.", nameof(vectors));
            }

            snapshot.Add(new(entry.Key, (float[])entry.Value.Clone()));
        }

        _entries = snapshot.ToArray();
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
        Validate(query);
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

    /// <summary>Validates owned and query vectors.</summary>
    /// <param name="vector">Vector to validate.</param>
    /// <exception cref="ArgumentException">Invalid vector or arguments.</exception>
    /// <exception cref="ArgumentNullException">Null argument.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Invalid bound or metric.</exception>
    private void Validate(float[] vector)
    {
        ArgumentNullException.ThrowIfNull(vector);
        if (vector.Length != _dimension)
        {
            throw new ArgumentException("Vector dimension mismatch.", nameof(vector));
        }

        foreach (var component in vector)
        {
            if (!float.IsFinite(component))
            {
                throw new ArgumentException("Vector components must be finite.", nameof(vector));
            }
        }
    }
}
