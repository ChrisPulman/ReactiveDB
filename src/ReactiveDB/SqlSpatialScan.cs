// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Replaces a table scan with spatial index candidates. The query still evaluates its complete filter.</summary>
internal static class SqlSpatialScan
{
    /// <summary>Bit of point geometry, which has the kind value zero.</summary>
    private const int Points = 1;

    /// <summary>Bits of geometry with an interior.</summary>
    private const int Surfaces = (1 << (int)GeometryKind.Polygon) | (1 << (int)GeometryKind.MultiPolygon);

    /// <summary>Narrows a materialized table relation when that cannot change the result or hide an error.</summary>
    /// <param name="relation">Relation of a table, a view with known columns, or a function.</param>
    /// <param name="statement">Query over the relation.</param>
    /// <param name="bindings">Loaded extension functions.</param>
    /// <param name="mark">Plan position before the relation was bound.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>A narrowed relation or the original one.</returns>
    internal static SqlResult Narrow(SqlResult relation, Match statement, SqlStatementBindings? bindings, int mark, CancellationToken token)
    {
        var filter = statement.Groups["filter"];
        if (bindings is null || relation.Origin!.Table is not { } table || !filter.Success || SqlSampling.Requested(statement)
            || Search(table, SqlProjection.Source(statement, false), filter.Value, bindings, token) is not { } found)
        {
            return relation;
        }

        SqlExplain.Rewind(mark);
        SqlExplain.Scan("spatial index", found.Rows.Count);
        SqlExplain.Field("scan_index", found.Index.Describe());
        SqlExplain.Field("scan_residual", filter.Value);
        return SqlExtensions.Bind(found.Rows.ToAsyncEnumerable(), relation.Origin.Statement, table.Layout.Selectors, token, scan: (table.Layout, true));
    }

    /// <summary>Finds the smallest candidate set of a conjunction.</summary>
    /// <param name="table">Table version.</param>
    /// <param name="source">Table name or alias of the statement.</param>
    /// <param name="filter">Complete filter.</param>
    /// <param name="bindings">Loaded extension functions.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Candidates and their index, or null when a complete scan is required.</returns>
    private static (List<SqlRecord> Rows, SqlSpatialIndex Index)? Search(SqlTable table, string source, string filter, SqlStatementBindings bindings, CancellationToken token)
    {
        if (SqlPredicateTerms.Split(filter) is not { } parts)
        {
            return null;
        }

        (List<SqlRecord> Rows, SqlSpatialIndex Index)? best = null;
        foreach (var part in parts)
        {
            if (SqlPredicateTerms.Bind(table.Layout, source, part) is not null)
            {
                continue;
            }

            if (Candidates(table, source, part.Trim(), bindings, token) is not { } found)
            {
                return null;
            }

            if (best is null || found.Rows.Count < best.Value.Rows.Count)
            {
                best = found;
            }
        }

        return best;
    }

    /// <summary>Searches the index of one spatial predicate.</summary>
    /// <param name="table">Table version.</param>
    /// <param name="source">Table name or alias of the statement.</param>
    /// <param name="text">Conjunct.</param>
    /// <param name="bindings">Loaded extension functions.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Candidates and their index, or null for another predicate.</returns>
    private static (List<SqlRecord> Rows, SqlSpatialIndex Index)? Candidates(SqlTable table, string source, string text, SqlStatementBindings bindings, CancellationToken token)
    {
        if (SqlMethodCall.Read(text) is not ({ } name, { } arguments) || name is not ("ST_INTERSECTS" or "ST_CONTAINS" or "ST_WITHIN"))
        {
            return null;
        }

        var first = SqlMethodCall.Position(table.Layout, source, arguments[0]);
        var position = first >= 0 ? first : SqlMethodCall.Position(table.Layout, source, arguments[1]);
        if (Find(table, position) is not { } index
            || SqlMethodCall.Constant(arguments[first >= 0 ? 1 : 0], bindings) is not ManagedGeometry geometry)
        {
            return null;
        }

        var kind = SqlSpatialHierarchy.Inspect(geometry, out var bounds);

        // A constant with unknown bounds accepts no stored kind, so the complete scan compares it.
        var accepted = Accepted(name, first >= 0, kind);
        return index.Search(table.Data.Current.Rows, bounds, accepted, token) is { } rows ? (rows, index) : null;
    }

    /// <summary>Finds a current spatial index and reports one that needs a rebuild.</summary>
    /// <param name="table">Table version.</param>
    /// <param name="position">Column position.</param>
    /// <returns>The index, or null.</returns>
    private static SqlSpatialIndex? Find(SqlTable table, int position)
    {
        foreach (var method in table.Methods)
        {
            if (method is not SqlSpatialIndex index || index.Position != position)
            {
                continue;
            }

            if (!index.Definition.Stale)
            {
                return index;
            }

            SqlExplain.Field("scan_rejected", $"spatial index {index.Describe()}: requires REINDEX");
        }

        return null;
    }

    /// <summary>Gets the stored kinds for which the exact predicate cannot raise an error.</summary>
    /// <param name="name">Predicate name.</param>
    /// <param name="columnFirst">Whether the column is the first argument.</param>
    /// <param name="constant">Bit of the constant geometry kind.</param>
    /// <returns>Accepted kind bits.</returns>
    private static int Accepted(string name, bool columnFirst, int constant)
    {
        var withPoint = (constant & Points) != 0 ? Surfaces : 0;
        var withSurface = (constant & Surfaces) != 0 ? Points : 0;
        if (name == "ST_INTERSECTS")
        {
            return withPoint | withSurface | (constant & Points);
        }

        // The container is the first argument of ST_Contains and the second argument of ST_Within.
        return (name == "ST_CONTAINS") == columnFirst ? withPoint : withSurface;
    }
}
