// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Immutable managed proximity graph with explicitly bounded traversal.</summary>
/// <typeparam name="TKey">Key type.</typeparam>
internal sealed class ApproximateVectorGraph<TKey>
    where TKey : notnull
{
    /// <summary>Owned entries.</summary>
    private readonly KeyValuePair<TKey, float[]>[] _entries;

    /// <summary>Bounded adjacency lists.</summary>
    private readonly int[][] _neighbors;

    /// <summary>Required vector dimension.</summary>
    private readonly int _dimension;

    /// <summary>Ranking metric.</summary>
    private readonly VectorSearchMetric _metric;

    /// <summary>Seed-selected entry point.</summary>
    private readonly int _entry;

    /// <summary>Initializes a new instance of the <see cref="ApproximateVectorGraph{TKey}"/> class.</summary>
    /// <param name="vectors">Keyed vectors.</param>
    /// <param name="dimension">Vector dimension.</param>
    /// <param name="degree">Maximum outgoing edges.</param>
    /// <param name="metric">Graph metric.</param>
    /// <param name="seed">Deterministic entry seed.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <exception cref="ArgumentException">Invalid vector.</exception>
    /// <exception cref="ArgumentNullException">Null argument.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Invalid bound or metric.</exception>
    /// <exception cref="OperationCanceledException">Cancellation requested.</exception>
    internal ApproximateVectorGraph(IEnumerable<KeyValuePair<TKey, float[]>> vectors, int dimension, int degree, VectorSearchMetric metric, int seed, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(vectors);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(degree);
        if (!Enum.IsDefined(metric))
        {
            throw new ArgumentOutOfRangeException(nameof(metric));
        }

        cancellationToken.ThrowIfCancellationRequested();
        var snapshot = new List<KeyValuePair<TKey, float[]>>();
        foreach (var entry in vectors)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ArgumentNullException.ThrowIfNull(entry.Value);
            snapshot.Add(new(entry.Key, (float[])entry.Value.Clone()));
        }

        _entries = snapshot.ToArray();
        _ = new ExactVectorIndex<TKey>(_entries, dimension);
        _dimension = dimension;
        _metric = metric;
        _entry = _entries.Length == 0 ? 0 : (int)((uint)seed % (uint)_entries.Length);
        _neighbors = new int[_entries.Length][];
        for (var index = 0; index < _entries.Length; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var heap = new PriorityQueue<int, (double Distance, int Order)>();
            for (var candidate = 0; candidate < _entries.Length; candidate++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var distance = ExactVectorDistance.Measure(_entries[index].Value, _entries[candidate].Value, metric);
                if (candidate == index)
                {
                    continue;
                }

                heap.Enqueue(candidate, (-distance, -candidate));
                if (heap.Count > degree)
                {
                    _ = heap.Dequeue();
                }
            }

            _neighbors[index] = new int[heap.Count + 1];
            _neighbors[index][heap.Count] = (index + 1) % _entries.Length;
            for (var edge = heap.Count - 1; edge >= 0; edge--)
            {
                _neighbors[index][edge] = heap.Dequeue();
            }
        }
    }

    /// <summary>Returns up to k hits after at most candidateBreadth vector evaluations.</summary>
    /// <param name="query">Query vector.</param>
    /// <param name="k">Result limit.</param>
    /// <param name="candidateBreadth">Evaluation budget.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Stable distance-ordered hits.</returns>
    /// <exception cref="ArgumentException">Invalid vector.</exception>
    /// <exception cref="ArgumentNullException">Null argument.</exception>
    /// <exception cref="ArgumentOutOfRangeException">Invalid bound or metric.</exception>
    /// <exception cref="OperationCanceledException">Cancellation requested.</exception>
    internal VectorSearchHit<TKey>[] Search(float[] query, int k, int candidateBreadth, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(k);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(candidateBreadth);
        _ = new ExactVectorIndex<int>([new(0, query)], _dimension);
        cancellationToken.ThrowIfCancellationRequested();
        var frontier = new PriorityQueue<int, (double Distance, int Order)>();
        var visited = new HashSet<int>();
        var hits = new List<(int Order, double Distance)>();
        if (_entries.Length > 0)
        {
            Visit(_entry);
        }

        while (frontier.TryDequeue(out var current, out _) && visited.Count < candidateBreadth)
        {
            cancellationToken.ThrowIfCancellationRequested();
            foreach (var neighbor in _neighbors[current])
            {
                if (visited.Count == candidateBreadth)
                {
                    break;
                }

                if (!visited.Contains(neighbor))
                {
                    Visit(neighbor);
                }
            }
        }

        hits.Sort(static (left, right) =>
        {
            var comparison = left.Distance.CompareTo(right.Distance);
            return comparison == 0 ? left.Order.CompareTo(right.Order) : comparison;
        });
        var result = new VectorSearchHit<TKey>[Math.Min(k, hits.Count)];
        for (var index = 0; index < result.Length; index++)
        {
            var hit = hits[index];
            result[index] = new(_entries[hit.Order].Key, hit.Distance);
        }

        return result;

        void Visit(int order)
        {
            cancellationToken.ThrowIfCancellationRequested();
            _ = visited.Add(order);
            var distance = ExactVectorDistance.Measure(query, _entries[order].Value, _metric);
            hits.Add((order, distance));
            frontier.Enqueue(order, (distance, order));
        }
    }
}
