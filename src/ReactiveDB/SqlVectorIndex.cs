// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text.RegularExpressions;
using Records = System.Collections.Immutable.ImmutableDictionary<object, ReactiveDB.SqlRecord>;

namespace ReactiveDB;

/// <summary>Finds near vectors for queries that accept approximate results.</summary>
internal sealed class SqlVectorIndex : SqlMethodIndex
{
    /// <summary>Accepted column types.</summary>
    private static readonly Regex VectorType = new(
        @"\A(?<element>\w+)\s*\[\s*(?<width>[0-9]+)\s*\]\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Graph and later changes.</summary>
    private readonly SqlMethodState<SqlVectorNodes> _state;

    /// <summary>Initializes a new instance of the <see cref="SqlVectorIndex"/> class.</summary>
    /// <param name="definition">Stored declaration.</param>
    /// <param name="position">Vector column position.</param>
    /// <param name="column">Vector column.</param>
    /// <exception cref="FormatException">The column is not a fixed-size array of floating-point numbers.</exception>
    internal SqlVectorIndex(SqlMethodDefinition definition, int position, SqlColumn column)
        : this(definition, position, ReadDimension(column), new(null, []))
    {
    }

    /// <summary>Initializes a new instance of the <see cref="SqlVectorIndex"/> class for another table version.</summary>
    /// <param name="definition">Stored declaration.</param>
    /// <param name="position">Vector column position.</param>
    /// <param name="dimension">Required components.</param>
    /// <param name="state">Graph and later changes.</param>
    private SqlVectorIndex(SqlMethodDefinition definition, int position, int dimension, SqlMethodState<SqlVectorNodes> state)
        : base(definition, position)
    {
        Dimension = dimension;
        _state = state;
    }

    /// <summary>Gets the required number of components.</summary>
    internal int Dimension { get; }

    /// <summary>Gets the graph parameters.</summary>
    internal SqlVectorOptions Options => Definition.Vector!;

    /// <summary>Gets the built graph, or null before the first use.</summary>
    internal SqlVectorGraph? Graph => _state.Built?.Graph;

    /// <inheritdoc/>
    internal override bool Pending => _state.Built is null;

    /// <inheritdoc/>
    internal override long EntryCount => _state.Built?.Count ?? 0;

    /// <inheritdoc/>
    internal override long EstimatedBytes => _state.Built?.EstimatedBytes ?? 0;

    /// <summary>Validates and converts a stored or query vector.</summary>
    /// <param name="value">List value, or null.</param>
    /// <returns>Single-precision components, or null.</returns>
    /// <exception cref="FormatException">The vector cannot be ranked by this index.</exception>
    internal float[]? Read(object? value)
    {
        if (value is null)
        {
            return null;
        }

        var items = SqlList.List(value);
        if (items.Count != Dimension)
        {
            throw Invalid(string.Create(CultureInfo.InvariantCulture, $"requires {Dimension} components, but the vector has {items.Count}"));
        }

        var vector = new float[Dimension];
        for (var index = 0; index < vector.Length; index++)
        {
            var component = items[index] is { } item ? (float)SqlWideMath.ToDouble(item) : float.NaN;
            if (!float.IsFinite(component))
            {
                throw Invalid("requires finite single-precision components");
            }

            // Adding zero gives both zeros the same bits.
            vector[index] = component + 0F;
        }

        return Options.Metric == VectorSearchMetric.Cosine && SqlVectorKernel.Dot(vector, vector) <= 0
            ? throw Invalid("uses cosine distance and does not accept a zero vector")
            : vector;
    }

    /// <inheritdoc/>
    internal override SqlMethodIndex Apply(Records before, Records after, ICollection<object> keys, CancellationToken token)
    {
        foreach (var key in keys)
        {
            token.ThrowIfCancellationRequested();
            if (after.TryGetValue(key, out var row))
            {
                _ = Read(row.Values[Position]);
            }
        }

        return new SqlVectorIndex(Definition, Position, Dimension, _state.Change(keys));
    }

    /// <inheritdoc/>
    internal override void Prepare(Records rows, CancellationToken token) => _ = Nodes(rows, token);

    /// <summary>Finds candidate rows in key order. The caller ranks them with the stored vectors.</summary>
    /// <param name="rows">Rows of this version.</param>
    /// <param name="query">Validated query vector.</param>
    /// <param name="count">Requested rows.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>At least the requested rows, or null when the table has too few vectors.</returns>
    internal List<SqlRecord>? Search(Records rows, float[] query, long count, CancellationToken token)
    {
        var nodes = Nodes(rows, token);
        var candidates = Changed(rows, query, token);
        var changed = _state.Changed;
        var live = nodes.Count - Described(nodes, changed);
        if (count > live + candidates.Count)
        {
            return null;
        }

        var needed = Math.Min(count, live);
        var breadth = nodes.Graph.Scale(needed);
        if (needed != 0 && !Collect(nodes.Graph.Search(query, breadth, Accept, token)))
        {
            _ = Collect(nodes.Graph.Exact(query, breadth, Accept, token));
        }

        candidates.Sort(static (left, right) =>
        {
            var rank = left.Rank.CompareTo(right.Rank);
            return rank != 0 ? rank : SqlVectorNodes.CompareKeys(left.Row.Key, right.Row.Key);
        });
        return Take(candidates, (int)count);

        bool Accept(int node) => nodes.Members(node).Exists(key => !changed.Contains(key));

        bool Collect(List<(double Rank, int Node)> hits)
        {
            var found = new List<(double Rank, SqlRecord Row)>();
            foreach (var (rank, node) in hits)
            {
                foreach (var key in nodes.Members(node))
                {
                    if (!changed.Contains(key))
                    {
                        found.Add((rank, rows[key]));
                    }
                }
            }

            if (found.Count < needed)
            {
                return false;
            }

            candidates.AddRange(found);
            return true;
        }
    }

    /// <inheritdoc/>
    protected override SqlMethodIndex Rename(SqlMethodDefinition renamed) => new SqlVectorIndex(renamed, Position, Dimension, _state);

    /// <summary>Reads the array width of a supported column.</summary>
    /// <param name="column">Column to index.</param>
    /// <returns>Required components.</returns>
    /// <exception cref="FormatException">The column has another type.</exception>
    private static int ReadDimension(SqlColumn column)
    {
        var type = VectorType.Match(column.TypeName);
        return SqlCast.ScalarName(type.Groups["element"].Value) is "REAL" or "DOUBLE"
            ? int.Parse(type.Groups["width"].ValueSpan, NumberStyles.None, CultureInfo.InvariantCulture)
            : throw new FormatException($"An HNSW index requires a fixed-size FLOAT or DOUBLE array. '{SqlQuotedNames.Decode(column.Name)}' is {column.TypeName}.");
    }

    /// <summary>Keeps the nearest rows and every row that ties with the last one, in key order.</summary>
    /// <param name="ranked">Rows in rank and key order.</param>
    /// <param name="count">Requested rows.</param>
    /// <returns>Rows in key order.</returns>
    private static List<SqlRecord> Take(List<(double Rank, SqlRecord Row)> ranked, int count)
    {
        var last = count;
        while (last < ranked.Count && ranked[last].Rank.CompareTo(ranked[count - 1].Rank) == 0)
        {
            last++;
        }

        var rows = ranked[..last].ConvertAll(static item => item.Row);
        rows.Sort(static (left, right) => SqlVectorNodes.CompareKeys(left.Key, right.Key));
        return rows;
    }

    /// <summary>Counts the changed rows that the graph still contains.</summary>
    /// <param name="nodes">Graph rows.</param>
    /// <param name="changed">Changed row keys.</param>
    /// <returns>Number of outdated graph rows.</returns>
    private static int Described(SqlVectorNodes nodes, System.Collections.Immutable.ImmutableHashSet<object> changed)
    {
        var count = 0;
        foreach (var key in changed)
        {
            count += nodes.Contains(key) ? 1 : 0;
        }

        return count;
    }

    /// <summary>Ranks the rows that the graph does not describe.</summary>
    /// <param name="rows">Rows of this version.</param>
    /// <param name="query">Query vector.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Changed rows with their ranks.</returns>
    private List<(double Rank, SqlRecord Row)> Changed(Records rows, float[] query, CancellationToken token)
    {
        var result = new List<(double Rank, SqlRecord Row)>();
        foreach (var key in _state.Changed)
        {
            token.ThrowIfCancellationRequested();
            if (rows.TryGetValue(key, out var row) && Read(row.Values[Position]) is { } vector)
            {
                result.Add((SqlVectorKernel.Rank(query, vector, Options.Metric), row));
            }
        }

        return result;
    }

    /// <summary>Gets the graph of this version.</summary>
    /// <param name="rows">Rows of this version.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>The graph and its rows.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private SqlVectorNodes Nodes(Records rows, CancellationToken token) =>
        _state.Get(rows, (source, cancel) => new SqlVectorNodes(source, row => Read(row.Values[Position]), Options, cancel), token);

    /// <summary>Creates an error that names the index.</summary>
    /// <param name="reason">Reason of the rejection.</param>
    /// <returns>Error.</returns>
    private FormatException Invalid(string reason) => new($"Vector index '{SqlQuotedNames.Decode(Definition.Name)}' {reason}.");
}
