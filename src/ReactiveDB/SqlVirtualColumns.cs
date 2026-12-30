// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;
using Pair = ReactiveDB.SqlJoinPair;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Retains virtual source fields without expanding wildcard output.</summary>
internal static class SqlVirtualColumns
{
    /// <summary>Binds a relation while preserving its virtual wildcard fields.</summary>
    /// <param name="relation">Source relation.</param>
    /// <param name="statement">Selection.</param>
    /// <param name="queries">Nested bindings.</param>
    /// <param name="cancellationToken">Query cancellation.</param>
    /// <returns>Projected relation.</returns>
    internal static SqlResult Select(SqlResult relation, Match statement, SqlSubqueries? queries, CancellationToken cancellationToken)
    {
        var columns = Columns(relation, relation.Names);
        if (relation.Origin?.Hidden is not { } hidden)
        {
            return SqlExtensions.Bind(relation.Rows, statement, columns, cancellationToken, queries: queries);
        }

        foreach (var column in hidden)
        {
            columns.Add(column.Key, SqlDeclaredReader<Row>.Bind(row => row[column.Key], column.Value));
        }

        var qualified = new Dictionary<string, Func<Row, object?>>(columns, StringComparer.OrdinalIgnoreCase);
        SqlProjection.Qualify(statement, columns, qualified);
        var selected = SqlExtensions.Bind(relation.Rows, SqlJsonTable.Projection(statement), qualified, cancellationToken, relation.Names, queries);
        return Bare(statement)
            ? selected with { Rows = relation.Rows, Origin = relation.Origin with { Hidden = hidden } }
            : selected;
    }

    /// <summary>Adds qualified virtual fields to the join scope.</summary>
    /// <param name="right">Right relation.</param>
    /// <param name="statement">Join statement.</param>
    /// <param name="schema">Join bindings.</param>
    internal static void Join(SqlResult right, Match statement, SqlJoinSchema schema)
    {
        if (right.Origin?.Hidden is not { } hidden)
        {
            return;
        }

        var alias = SqlProjection.Source(statement, true);
        foreach (var column in hidden)
        {
            var read = SqlDeclaredReader<Pair>.Bind(pair => pair.Right?[column.Key], column.Value);
            schema.Scope.Add($"{alias}.{column.Key}", read);
            _ = schema.Scope.TryAdd(column.Key, read);
        }
    }

    /// <summary>Identifies an unmodified internal wildcard scan.</summary>
    /// <param name="statement">Source scan.</param>
    /// <returns>Whether raw source rows preserve the complete selection.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool Bare(Match statement) => statement.Value.Trim().Equals($"SELECT * FROM {statement.Groups["table"].Value}", StringComparison.OrdinalIgnoreCase);

    /// <summary>Projects virtual sources to their visible public schema.</summary>
    /// <param name="result">Completed query.</param>
    /// <returns>Rows containing only selected fields.</returns>
    internal static SqlResult Public(SqlResult result) => result.Origin?.Hidden is null ? result : result with
    {
        Rows = result.Rows.Select(row => (Row)Visible(row, result.Names)),
        Origin = result.Origin with { Hidden = null },
    };

    /// <summary>Creates typed readers for visible source columns.</summary>
    /// <param name="relation">Source relation.</param>
    /// <param name="names">Public labels in projection order.</param>
    /// <param name="declarations">Resolved input declarations, including catalog types when available.</param>
    /// <returns>Visible readers.</returns>
    internal static Dictionary<string, Func<Row, object?>> Columns(SqlResult relation, string[] names, string?[]? declarations = null)
    {
        declarations ??= relation.Origin?.CastTypes;
        var columns = new Dictionary<string, Func<Row, object?>>(names.Length, StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < relation.Names.Length; i++)
        {
            var column = relation.Names[i];
            object? Read(Row row) => row[column];
            var read = relation.Origin?.Structs?[i] is { } fields
                ? fields.Rebind(Read)
                : SqlDeclaredReader<Row>.Bind(Read, declarations?[i]);
            columns.Add(names[i], SqlCollatedReader<Row>.Attach(read, SqlTextPolicy.At(relation.Origin?.Policies, i)));
        }

        return columns;
    }

    /// <summary>Copies visible cells at the public query boundary.</summary>
    /// <param name="row">Internal source row.</param>
    /// <param name="names">Selected names.</param>
    /// <returns>Public result row.</returns>
    private static Dictionary<string, object?> Visible(Row row, string[] names)
    {
        var visible = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in names)
        {
            visible.Add(name, row[name]);
        }

        return visible;
    }
}
