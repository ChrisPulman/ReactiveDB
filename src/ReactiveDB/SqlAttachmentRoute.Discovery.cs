// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Routes discovery commands over statement-local attachment snapshots.</summary>
internal sealed partial class SqlAttachmentRoute
{
    /// <summary>Streams metadata from captured catalogs in alias order.</summary>
    /// <param name="catalogs">Statement snapshots.</param>
    /// <param name="token">Listing cancellation.</param>
    /// <returns>Expanded rows labeled with the captured database name.</returns>
    internal static IEnumerable<object?[]> TableRows(List<(string Name, DatabaseSnapshot Snapshot)> catalogs, CancellationToken token)
    {
        foreach (var (name, snapshot) in catalogs)
        {
            var information = (SqlInformation)snapshot.ResolveSource("information_schema.tables");
            foreach (var row in information.AllTables())
            {
                token.ThrowIfCancellationRequested();
                row[0] = name;
                yield return row;
            }
        }
    }

    /// <summary>Resolves attachment-aware catalog listings before ordinary name binding.</summary>
    /// <param name="sql">Original statement.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Discovery result or null for primary binding.</returns>
    internal SqlResult? Discover(string sql, CancellationToken token)
    {
        var text = sql.AsSpan().TrimStart();
        if (!text.StartsWith("SHOW", StringComparison.OrdinalIgnoreCase)
            && !text.StartsWith("PRAGMA", StringComparison.OrdinalIgnoreCase)
            && !text.StartsWith("--", StringComparison.Ordinal)
            && !text.StartsWith("/*", StringComparison.Ordinal))
        {
            return null;
        }

        token.ThrowIfCancellationRequested();
        var match = SqlDescribe.Command.Match(SqlPragmaShowTables.Normalize(SqlComments.Normalize(sql).TrimEnd()));
        if (!match.Success)
        {
            return null;
        }

        if (match.Groups["databases"].Success)
        {
            var rows = new List<object?[]>(bindings.Count + 1) { new[] { (object?)SqlInformation.Catalog } };
            foreach (var name in bindings.Keys.Order(StringComparer.Ordinal))
            {
                rows.Add([name]);
            }

            return SqlDescribe.CatalogListing(rows, false, token);
        }

        return match.Groups["all"].Success ? AllTables(token) : Scoped(match, token);
    }

    /// <summary>Captures all attached catalogs before exposing their relation metadata.</summary>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Expanded table listing.</returns>
    private SqlResult AllTables(CancellationToken token)
    {
        var catalogs = new List<(string Name, DatabaseSnapshot Snapshot)> { (SqlInformation.Catalog, primary) };
        foreach (var name in bindings.Keys.Order(StringComparer.Ordinal))
        {
            token.ThrowIfCancellationRequested();
            catalogs.Add((name, Capture(bindings[name])));
        }

        return SqlDescribe.CatalogListing(TableRows(catalogs, token), true, token);
    }

    /// <summary>Routes explicit attachment scopes while preserving primary fallback.</summary>
    /// <param name="match">Parsed discovery command.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Scoped result or null.</returns>
    private SqlResult? Scoped(System.Text.RegularExpressions.Match match, CancellationToken token)
    {
        if (match.Groups["schemas"].Success)
        {
            return SchemaListing(SqlIdentifier.Decode(match.Groups["database"].Value), token);
        }

        return match.Groups["list"].Success ? TableListing(match, token) : null;
    }

    /// <summary>Lists schemas in the explicit catalog or the selected catalog.</summary>
    /// <param name="alias">Explicit catalog name, or empty for the active catalog.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Schema metadata or null for ordinary unknown-catalog handling.</returns>
    private SqlResult? SchemaListing(string alias, CancellationToken token)
    {
        var snapshot = alias.Length == 0 ? Active : ExplicitSnapshot(alias);
        return snapshot is null ? null : SqlDescribe.ListSchemas(string.Empty, snapshot.ResolveSource, token);
    }

    /// <summary>Resolves explicit catalog listings and active-schema defaults independently.</summary>
    /// <param name="match">Parsed SHOW TABLES command.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Table metadata or null for ordinary local scope handling.</returns>
    private SqlResult? TableListing(System.Text.RegularExpressions.Match match, CancellationToken token)
    {
        var catalog = SqlIdentifier.Decode(match.Groups["catalog"].Value);
        var scope = match.Groups["scope"].Value;
        if (catalog.Length != 0)
        {
            var snapshot = ExplicitSnapshot(catalog);
            return snapshot is null ? null : SqlDescribe.ListTables(scope, string.Empty, snapshot.ResolveSource, token);
        }

        if (scope.Length == 0)
        {
            var schema = selection?.Schema ?? SqlInformation.Schema;
            return SqlDescribe.ListTables(SqlIdentifier.Quote(schema), string.Empty, Active.ResolveSource, token);
        }

        var explicitCatalog = ExplicitSnapshot(SqlIdentifier.Decode(scope));
        return explicitCatalog is null ? null : SqlDescribe.ListTables(string.Empty, string.Empty, explicitCatalog.ResolveSource, token);
    }

    /// <summary>Reuses one committed snapshot per attached handle for the statement.</summary>
    /// <param name="database">Attached handle.</param>
    /// <returns>Captured committed catalog.</returns>
    private DatabaseSnapshot Capture(SqlAttachedDatabase database)
    {
        ref var snapshot = ref System.Runtime.InteropServices.CollectionsMarshal.GetValueRefOrAddDefault(_snapshots, database.Executor, out _);
        return snapshot ??= database.Current;
    }
}
