// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>A deterministic layered proximity graph over distinct vectors.</summary>
internal sealed class SqlVectorGraph
{
    /// <summary>Calibration queries.</summary>
    private const int SampleCount = 128;

    /// <summary>Neighbors compared for each calibration query.</summary>
    private const int SampleLimit = 10;

    /// <summary>Links on the base layer for each link above it.</summary>
    private const int BaseFactor = 2;

    /// <summary>Growth of the breadth for each calibration step.</summary>
    private const int BreadthFactor = 2;

    /// <summary>Highest layer.</summary>
    private const int MaximumLevel = 15;

    /// <summary>Bits in one visited word.</summary>
    private const int WordBits = 64;

    /// <summary>Distinct vectors.</summary>
    private readonly float[][] _vectors;

    /// <summary>Lengths of the vectors for the cosine metric.</summary>
    private readonly double[] _norms;

    /// <summary>Neighbors by node and layer. The first element is the number of neighbors.</summary>
    private readonly int[][][] _links;

    /// <summary>Construction parameters.</summary>
    private readonly SqlVectorOptions _options;

    /// <summary>Entry node on the highest layer.</summary>
    private int _entry;

    /// <summary>Initializes a new instance of the <see cref="SqlVectorGraph"/> class.</summary>
    /// <param name="vectors">Distinct vectors in a stable order.</param>
    /// <param name="options">Construction parameters.</param>
    /// <param name="token">Cancellation token.</param>
    internal SqlVectorGraph(float[][] vectors, SqlVectorOptions options, CancellationToken token)
    {
        _vectors = vectors;
        _options = options;
        _norms = options.Metric == VectorSearchMetric.Cosine ? Array.ConvertAll(vectors, SqlVectorKernel.Norm) : new double[vectors.Length];
        _links = new int[vectors.Length][][];
        for (var node = 0; node < vectors.Length; node++)
        {
            token.ThrowIfCancellationRequested();
            Insert(node, token);
        }

        (Breadth, Recall) = Calibrate(token);
    }

    /// <summary>Gets the calibrated number of candidates that a search retains.</summary>
    internal int Breadth { get; }

    /// <summary>Gets the recall measured with the calibration sample.</summary>
    internal double Recall { get; }

    /// <summary>Gets the number of retained link slots.</summary>
    internal long LinkSlots
    {
        get
        {
            var slots = 0L;
            foreach (var layers in _links)
            {
                foreach (var layer in layers)
                {
                    slots += layer.Length;
                }
            }

            return slots;
        }
    }

    /// <summary>Scales the calibrated breadth to the number of requested rows.</summary>
    /// <param name="count">Requested rows.</param>
    /// <returns>Number of candidates to retain.</returns>
    internal int Scale(long count) => (int)Math.Min(_vectors.Length, Math.Max(Breadth, count * Breadth / SampleLimit));

    /// <summary>Finds near nodes in ascending rank and node order.</summary>
    /// <param name="query">Validated query vector.</param>
    /// <param name="breadth">Number of accepted candidates to retain.</param>
    /// <param name="accept">Tests whether a node can be returned.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Candidates. A breadth that covers the graph is exact.</returns>
    internal List<(double Rank, int Node)> Search(float[] query, int breadth, Func<int, bool> accept, CancellationToken token)
    {
        if (breadth >= _vectors.Length)
        {
            return Exact(query, breadth, accept, token);
        }

        var entry = Descend(query, 0, token);
        return Layer(query, entry, (0, breadth), accept, token);
    }

    /// <summary>Ranks every accepted node.</summary>
    /// <param name="query">Validated query vector.</param>
    /// <param name="limit">Number of nodes to retain.</param>
    /// <param name="accept">Tests whether a node can be returned.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Nearest nodes in ascending rank and node order.</returns>
    internal List<(double Rank, int Node)> Exact(float[] query, int limit, Func<int, bool> accept, CancellationToken token)
    {
        var nearest = new PriorityQueue<int, (double Rank, int Node)>();
        var length = SqlVectorKernel.Norm(query);
        for (var node = 0; node < _vectors.Length; node++)
        {
            token.ThrowIfCancellationRequested();
            if (accept(node))
            {
                Retain(nearest, node, Rank(query, length, node), limit);
            }
        }

        return Drain(nearest);
    }

    /// <summary>Keeps the nearest nodes of a bounded queue.</summary>
    /// <param name="nearest">Queue with the farthest node first.</param>
    /// <param name="node">Candidate.</param>
    /// <param name="rank">Candidate rank.</param>
    /// <param name="limit">Queue capacity.</param>
    private static void Retain(PriorityQueue<int, (double Rank, int Node)> nearest, int node, double rank, int limit)
    {
        if (nearest.Count < limit)
        {
            nearest.Enqueue(node, (-rank, -node));
        }
        else
        {
            _ = nearest.EnqueueDequeue(node, (-rank, -node));
        }
    }

    /// <summary>Empties a bounded queue in ascending order.</summary>
    /// <param name="nearest">Queue with the farthest node first.</param>
    /// <returns>Ranked nodes.</returns>
    private static List<(double Rank, int Node)> Drain(PriorityQueue<int, (double Rank, int Node)> nearest)
    {
        var result = new List<(double Rank, int Node)>(nearest.Count);
        while (nearest.TryDequeue(out var node, out var priority))
        {
            result.Add((-priority.Rank, node));
        }

        result.Reverse();
        return result;
    }

    /// <summary>Mixes the seed and an ordinal without platform arithmetic.</summary>
    /// <param name="seed">Declared seed or earlier bits.</param>
    /// <param name="ordinal">Ordinal to mix.</param>
    /// <returns>Well distributed bits.</returns>
    private static ulong Mix(ulong seed, int ordinal)
    {
        const ulong increment = 0x9E3779B97F4A7C15;
        const ulong first = 0xBF58476D1CE4E5B9;
        const ulong second = 0x94D049BB133111EB;
        const int firstShift = 30;
        const int secondShift = 27;
        const int lastShift = 31;
        unchecked
        {
            var value = seed + (((ulong)(uint)ordinal + 1) * increment);
            value = (value ^ (value >> firstShift)) * first;
            value = (value ^ (value >> secondShift)) * second;
            return value ^ (value >> lastShift);
        }
    }

    /// <summary>Stores selected neighbors.</summary>
    /// <param name="links">Destination with its count first.</param>
    /// <param name="selected">Neighbors.</param>
    private static void Connect(int[] links, List<int> selected)
    {
        links[0] = selected.Count;
        selected.CopyTo(links, 1);
    }

    /// <summary>Chooses the highest layer of a node. Each layer keeps one node in m.</summary>
    /// <param name="node">Node.</param>
    /// <returns>Layer index.</returns>
    private int Level(int node)
    {
        var bits = Mix((ulong)_options.Seed, node);
        var links = (ulong)_options.Links;
        var level = 0;
        while (level < MaximumLevel && bits % links == 0)
        {
            bits /= links;
            level++;
        }

        return level;
    }

    /// <summary>Moves from the highest layer to the nearest entry above a layer.</summary>
    /// <param name="query">Query vector.</param>
    /// <param name="level">Layer that receives the entry.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Entry node.</returns>
    private int Descend(float[] query, int level, CancellationToken token)
    {
        var entry = _entry;
        for (var layer = _links[_entry].Length - 1; layer > level; layer--)
        {
            entry = Layer(query, entry, (layer, 1), static _ => true, token)[0].Node;
        }

        return entry;
    }

    /// <summary>Links one node into its layers.</summary>
    /// <param name="node">New node.</param>
    /// <param name="token">Cancellation token.</param>
    private void Insert(int node, CancellationToken token)
    {
        var level = Level(node);
        var layers = new int[level + 1][];
        for (var layer = 0; layer <= level; layer++)
        {
            layers[layer] = new int[Capacity(layer) + 1];
        }

        _links[node] = layers;
        if (node == 0)
        {
            return;
        }

        var top = _links[_entry].Length - 1;
        var entry = Descend(_vectors[node], level, token);
        for (var layer = Math.Min(level, top); layer >= 0; layer--)
        {
            var candidates = Layer(_vectors[node], entry, (layer, _options.ConstructionBreadth), static _ => true, token);
            Connect(layers[layer], Select(candidates, _options.Links));
            for (var index = 1; index <= layers[layer][0]; index++)
            {
                Link(layers[layer][index], node, layer);
            }

            entry = candidates[0].Node;
        }

        if (level > top)
        {
            _entry = node;
        }
    }

    /// <summary>Gets the most neighbors on a layer.</summary>
    /// <param name="layer">Layer index.</param>
    /// <returns>Neighbor capacity.</returns>
    private int Capacity(int layer) => layer == 0 ? _options.Links * BaseFactor : _options.Links;

    /// <summary>Adds a reverse link and prunes a full list.</summary>
    /// <param name="node">Existing node.</param>
    /// <param name="neighbor">New neighbor.</param>
    /// <param name="layer">Layer index.</param>
    private void Link(int node, int neighbor, int layer)
    {
        var links = _links[node][layer];
        if (links[0] < links.Length - 1)
        {
            links[0]++;
            links[links[0]] = neighbor;
            return;
        }

        var candidates = new List<(double Rank, int Node)>(links.Length) { (Rank(node, neighbor), neighbor) };
        for (var index = 1; index < links.Length; index++)
        {
            candidates.Add((Rank(node, links[index]), links[index]));
        }

        candidates.Sort();
        Connect(links, Select(candidates, links.Length - 1));
    }

    /// <summary>Prefers neighbors in different directions and fills free slots with the nearest others.</summary>
    /// <param name="candidates">Ranked candidates.</param>
    /// <param name="limit">Number of neighbors.</param>
    /// <returns>Selected nodes.</returns>
    private List<int> Select(List<(double Rank, int Node)> candidates, int limit)
    {
        var selected = new List<int>(limit);
        var skipped = new List<int>();
        foreach (var candidate in candidates)
        {
            if (selected.Count == limit)
            {
                return selected;
            }

            var direct = selected.TrueForAll(other => candidate.Rank < Rank(candidate.Node, other));
            (direct ? selected : skipped).Add(candidate.Node);
        }

        selected.AddRange(skipped[..Math.Min(skipped.Count, limit - selected.Count)]);
        return selected;
    }

    /// <summary>Ranks two nodes.</summary>
    /// <param name="left">First node.</param>
    /// <param name="right">Second node.</param>
    /// <returns>Rank.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private double Rank(int left, int right) => Rank(_vectors[left], _norms[left], right);

    /// <summary>Ranks a node for a query.</summary>
    /// <param name="query">Query vector.</param>
    /// <param name="length">Length of the query vector.</param>
    /// <param name="node">Node.</param>
    /// <returns>Rank.</returns>
    private double Rank(float[] query, double length, int node) => _options.Metric == VectorSearchMetric.Cosine
        ? SqlVectorKernel.Cosine(query, length, _vectors[node], _norms[node])
        : SqlVectorKernel.Rank(query, _vectors[node], _options.Metric);

    /// <summary>Searches one layer from an entry node.</summary>
    /// <param name="query">Query vector.</param>
    /// <param name="entry">First node.</param>
    /// <param name="scope">Layer index and number of accepted candidates.</param>
    /// <param name="accept">Tests whether a node can be returned.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Accepted candidates in ascending order.</returns>
    private List<(double Rank, int Node)> Layer(float[] query, int entry, (int Level, int Breadth) scope, Func<int, bool> accept, CancellationToken token)
    {
        var visited = new ulong[(_vectors.Length + WordBits - 1) / WordBits];
        var frontier = new PriorityQueue<int, (double Rank, int Node)>();
        var nearest = new PriorityQueue<int, (double Rank, int Node)>();
        var length = SqlVectorKernel.Norm(query);
        Visit(entry);
        while (frontier.TryDequeue(out var node, out var priority) && Useful(priority.Rank))
        {
            token.ThrowIfCancellationRequested();
            var links = _links[node][scope.Level];
            for (var index = 1; index <= links[0]; index++)
            {
                Visit(links[index]);
            }
        }

        return Drain(nearest);

        bool Useful(double rank)
        {
            _ = nearest.TryPeek(out _, out var farthest);
            return nearest.Count < scope.Breadth || rank <= -farthest.Rank;
        }

        void Visit(int node)
        {
            var bit = 1UL << (node % WordBits);
            ref var word = ref visited[node / WordBits];
            if ((word & bit) != 0)
            {
                return;
            }

            word |= bit;
            var rank = Rank(query, length, node);
            if (!Useful(rank))
            {
                return;
            }

            frontier.Enqueue(node, (rank, node));
            if (accept(node))
            {
                Retain(nearest, node, rank, scope.Breadth);
            }
        }
    }

    /// <summary>Raises the search breadth until the sample reaches the declared recall with a margin for other queries.</summary>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Search breadth and measured recall.</returns>
    private (int Breadth, double Recall) Calibrate(CancellationToken token)
    {
        var breadth = Math.Max(_options.SearchBreadth, SampleLimit);
        if (breadth >= _vectors.Length)
        {
            return (breadth, 1);
        }

        var queries = new float[SampleCount][];
        var limits = new double[queries.Length];
        for (var index = 0; index < queries.Length; index++)
        {
            queries[index] = Sample(index);
            limits[index] = Exact(queries[index], SampleLimit, static _ => true, token)[^1].Rank;
        }

        const int halves = 2;
        var target = (1 + (double)_options.Recall) / halves;
        while (true)
        {
            var recall = Measure(queries, limits, breadth, token);
            if (recall >= target)
            {
                return (breadth, recall);
            }

            breadth = (int)Math.Min(_vectors.Length, (long)breadth * BreadthFactor);
        }
    }

    /// <summary>Creates a calibration query from stored vectors.</summary>
    /// <param name="index">Query ordinal. Even queries lie between two vectors, and odd queries take each component from another vector.</param>
    /// <returns>Query vector.</returns>
    private float[] Sample(int index)
    {
        const float half = 0.5F;
        var first = Pick(index, 0);
        var second = Pick(index, 1);
        var query = new float[first.Length];
        for (var component = 0; component < query.Length; component++)
        {
            query[component] = int.IsEvenInteger(index) ? (first[component] * half) + (second[component] * half) : Pick(index, component)[component];
        }

        return SqlVectorKernel.Dot(query, query) > 0 ? query : first;
    }

    /// <summary>Selects a stored vector for a calibration query.</summary>
    /// <param name="query">Query ordinal.</param>
    /// <param name="ordinal">Selection ordinal within the query.</param>
    /// <returns>Stored vector.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private float[] Pick(int query, int ordinal) => _vectors[Mix(Mix((ulong)_options.Seed, query), ordinal) % (ulong)_vectors.Length];

    /// <summary>Measures the share of exact neighbors that a search finds.</summary>
    /// <param name="queries">Calibration queries.</param>
    /// <param name="limits">Rank of the last exact neighbor of each query.</param>
    /// <param name="breadth">Search breadth.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Lower recall of the even and the odd queries, from zero to one.</returns>
    private double Measure(float[][] queries, double[] limits, int breadth, CancellationToken token)
    {
        const int kinds = 2;
        var found = new int[kinds];
        for (var index = 0; index < queries.Length; index++)
        {
            var limit = limits[index];
            var hits = Search(queries[index], breadth, static _ => true, token);
            found[index % kinds] += Math.Min(SampleLimit, hits.FindAll(hit => hit.Rank <= limit).Count);
        }

        return (double)kinds * Math.Min(found[0], found[1]) / (SampleLimit * queries.Length);
    }
}
