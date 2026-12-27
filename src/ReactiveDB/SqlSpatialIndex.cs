// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Records = System.Collections.Immutable.ImmutableDictionary<object, ReactiveDB.SqlRecord>;

namespace ReactiveDB;

/// <summary>Finds rows whose geometry bounds touch a query envelope.</summary>
internal sealed class SqlSpatialIndex : SqlMethodIndex
{
    /// <summary>Hierarchy and later changes.</summary>
    private readonly SqlMethodState<SqlSpatialHierarchy> _state;

    /// <summary>Initializes a new instance of the <see cref="SqlSpatialIndex"/> class.</summary>
    /// <param name="definition">Stored declaration.</param>
    /// <param name="position">Geometry column position.</param>
    /// <param name="column">Geometry column.</param>
    /// <exception cref="FormatException">The column does not store geometry.</exception>
    internal SqlSpatialIndex(SqlMethodDefinition definition, int position, SqlColumn column)
        : this(definition, position, new SqlMethodState<SqlSpatialHierarchy>(null, []))
    {
        if (!column.TypeName.Equals("GEOMETRY", StringComparison.OrdinalIgnoreCase))
        {
            throw new FormatException($"An RTREE index requires a GEOMETRY column. '{SqlQuotedNames.Decode(column.Name)}' is {column.TypeName}.");
        }
    }

    /// <summary>Initializes a new instance of the <see cref="SqlSpatialIndex"/> class for another table version.</summary>
    /// <param name="definition">Stored declaration.</param>
    /// <param name="position">Geometry column position.</param>
    /// <param name="state">Hierarchy and later changes.</param>
    private SqlSpatialIndex(SqlMethodDefinition definition, int position, SqlMethodState<SqlSpatialHierarchy> state)
        : base(definition, position) => _state = state;

    /// <inheritdoc/>
    internal override bool Pending => _state.Built is null;

    /// <inheritdoc/>
    internal override long EntryCount => _state.Built?.Count ?? 0;

    /// <inheritdoc/>
    internal override long EstimatedBytes => _state.Built?.EstimatedBytes ?? 0;

    /// <inheritdoc/>
    internal override SqlMethodIndex Apply(Records before, Records after, ICollection<object> keys, CancellationToken token) =>
        new SqlSpatialIndex(Definition, Position, _state.Change(keys));

    /// <inheritdoc/>
    internal override void Prepare(Records rows, CancellationToken token) => _ = Hierarchy(rows, token);

    /// <summary>Finds candidate rows when every stored kind is accepted by the exact predicate.</summary>
    /// <param name="rows">Rows of this version.</param>
    /// <param name="query">Query bounds, absent for an empty geometry.</param>
    /// <param name="accepted">Bits of the geometry kinds that the predicate accepts.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Candidates, or null when a sequential scan could raise an error.</returns>
    internal List<SqlRecord>? Search(Records rows, SpatialEnvelope? query, int accepted, CancellationToken token)
    {
        var hierarchy = Hierarchy(rows, token);
        var kinds = hierarchy.Kinds;
        var result = new List<SqlRecord>();
        foreach (var key in _state.Changed)
        {
            token.ThrowIfCancellationRequested();
            if (!rows.TryGetValue(key, out var row))
            {
                continue;
            }

            kinds |= SqlSpatialHierarchy.Inspect(row.Values[Position], out var envelope);
            if (envelope is { } bounds && query is { } area && bounds.Intersects(area))
            {
                result.Add(row);
            }
        }

        if ((kinds & ~accepted) != 0)
        {
            return null;
        }

        if (query is not { } target)
        {
            return result;
        }

        foreach (var key in hierarchy.Envelopes.Search(target, token))
        {
            if (!_state.Changed.Contains(key))
            {
                result.Add(rows[key]);
            }
        }

        return result;
    }

    /// <inheritdoc/>
    protected override SqlMethodIndex Rename(SqlMethodDefinition renamed) => new SqlSpatialIndex(renamed, Position, _state);

    /// <summary>Gets the hierarchy of this version.</summary>
    /// <param name="rows">Rows of this version.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>The hierarchy.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private SqlSpatialHierarchy Hierarchy(Records rows, CancellationToken token) =>
        _state.Get(rows, (source, cancel) => new SqlSpatialHierarchy(source, Position, cancel), token);
}
