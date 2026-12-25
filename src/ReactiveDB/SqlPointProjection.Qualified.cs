// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Resolves explicit catalog point queries without constructing a general scan plan.</summary>
internal static partial class SqlPointProjection
{
    /// <summary>Only SQL syntax is shared. The current connection must resolve the alias on every call.</summary>
    private static readonly ConditionalWeakTable<string, QualifiedPoint> QualifiedStatements = new();

    /// <summary>Restricts the rewrite to a single unquoted table with no joins or nested expressions.</summary>
    private static readonly Regex Qualified = new(
        @"\A\s*SELECT\s+[a-z_]\w*(?:\s*,\s*[a-z_]\w*)*\s+FROM\s+(?<relation>(?<catalog>[a-z_]\w*)\.(?:(?<schema>[a-z_]\w*)\.)?(?<table>[a-z_]\w*))"
        + @"\s+WHERE\s+[a-z_]\w*\s*=\s*[+-]?[0-9]+\s*;?\s*\z",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Reuses the typed key binding for a table in a captured catalog.</summary>
    /// <param name="route">Statement-local snapshots.</param>
    /// <param name="sql">Original SQL.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Deferred point result or null to use general binding.</returns>
    internal static IAsyncEnumerable<Row>? BindQualified(SqlAttachmentRoute route, string sql, CancellationToken token)
    {
        if (!sql.Contains('.') || !sql.Contains('=') || sql.Contains("current_", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (!QualifiedStatements.TryGetValue(sql, out var point))
        {
            var match = Qualified.Match(sql.TrimEnd());
            if (!match.Success)
            {
                return null;
            }

            var relation = match.Groups["relation"];
            var table = match.Groups["table"].Value;
            var schema = match.Groups["schema"];
            var key = schema.Success ? SqlSchemaNames.Key(schema.Value, table) : table;
            var local = string.Concat(sql.AsSpan(0, relation.Index), key, sql.AsSpan(relation.Index + relation.Length));
            point = new(match.Groups["catalog"].Value, local);
            _ = QualifiedStatements.TryAdd(sql, point);
        }

        return route.ExplicitSnapshot(point.Catalog) is { } snapshot ? Bind(snapshot, point.Local, token) : null;
    }

    /// <summary>Holds a catalog identifier and a single local projection.</summary>
    /// <param name="Catalog">Alias resolved at execution.</param>
    /// <param name="Local">SQL using the table's schema key.</param>
    private sealed record QualifiedPoint(string Catalog, string Local);
}
