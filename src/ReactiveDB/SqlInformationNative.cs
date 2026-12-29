// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Native catalog relations over a captured catalog.</summary>
internal sealed partial class SqlInformation
{
    /// <summary>Only these prefixes can introduce a native source. Ordinary scalar calls skip regex matching.</summary>
    private static readonly SearchValues<string> NativePrefixes = SearchValues.Create(
        ["reactivedb_", "pragma_"],
        StringComparison.OrdinalIgnoreCase);

    /// <summary>Recognizes catalog function sources without rewriting quoted literals.</summary>
    private static readonly Regex NativeRelation = new(
        """'(?:[^']|'')*'|"(?:[^"]|"")*"|`(?:[^`]|``)*`|\[(?:[^\]]|\]\])*\]|(?<prefix>\b(?:FROM|JOIN))\s+(?:reactivedb_"""
        + @"(?<kind>tables|columns|schemas|views|constraints|indexes|dependencies|sequences|functions|prepared_statements|settings|logs|log_status|variables|rejects|reject_scans|index_methods|version|keywords|types|databases)|(?<pragma>pragma_(?:show_tables_expanded|show_tables|database_list|version|platform)))\s*\(\s*\)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Normalizes native functions into captured information sources.</summary>
    /// <param name="sql">Query text.</param>
    /// <param name="resolve">Captured resolver.</param>
    /// <returns>Query and resolver.</returns>
    internal static (string Sql, Func<string, ISqlSource> Resolve) PrepareNative(string sql, Func<string, ISqlSource> resolve) =>
        !sql.AsSpan().ContainsAny(NativePrefixes) ? (sql, resolve) : (NativeRelation.Replace(sql, ReplaceSource), resolve);

    /// <summary>Rewrites only the source calls recognized outside quoted tokens.</summary>
    /// <param name="match">Matched token or function.</param>
    /// <returns>Original token or bound catalog relation.</returns>
    private static string ReplaceSource(Match match) => match.Groups["prefix"].Success
        ? $"{match.Groups["prefix"].Value} information_schema.reactivedb_{match.Groups["kind"].Value}{match.Groups["pragma"].Value}"
        : match.Value;

    /// <summary>Hides the text of a view from a restricted session, because it can name relations and values that the session cannot read.</summary>
    /// <param name="entry">Captured entry.</param>
    /// <returns>View definition, or an empty string.</returns>
    private static string AccessibleDefinition(ITableState entry) =>
        SqlPermissionContext.Current is null && entry is SqlView view ? view.Definition : string.Empty;

    /// <summary>Builds table metadata and counts visible rows.</summary>
    /// <param name="name">Table name.</param>
    /// <param name="entry">Captured entry.</param>
    /// <param name="layout">SQL layout.</param>
    /// <param name="fields">Column names.</param>
    /// <param name="identity">Durable table identity or snapshot-local relation identifier.</param>
    /// <returns>Table metadata.</returns>
    private object?[] NativeTable(string name, ITableState entry, SqlLayout? layout, string[] fields, long identity)
    {
        var count = entry.RowCount;

        var table = entry as SqlTable;
        var (schema, relation) = SqlSchemaNames.Present(name);
        var definition = layout is null
            ? SqlQuotedNames.Restore(AccessibleDefinition(entry), true)
            : $"CREATE TABLE {SqlQuotedNames.Restore(name, true)} ({SqlQuotedNames.Restore(layout.Declaration, true)})";
        return [Catalog, 0, schema, SchemaId(schema), relation, identity, null, null, false, SqlSchemaNames.IsTemporary(name),
            layout?.KeyColumns.Count > 0, count, fields.Length, table is null ? null : table.Indexes.Length + table.Lookups.Length + table.Methods.Length + layout!.Positions.Length.CompareTo(0),
            layout?.CheckExpressions.Length, definition.Length == 0 ? null : definition];
    }

    /// <summary>Enumerates metadata with shared catalog object identifiers.</summary>
    /// <param name="columns">Select columns.</param>
    /// <param name="requested">Optional exact table name.</param>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>Metadata records.</returns>
    private IEnumerable<object?[]> NativeRows(bool columns, string? requested, CancellationToken token)
    {
        foreach (var (name, entry, identity) in Relations(token))
        {
            if (requested is not null && !SqlSchemaNames.Present(name).Name.Equals(requested, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var layout = (entry as SqlTable)?.Layout;
            string[] fields = [.. entry.ColumnNames];
            if (columns)
            {
                foreach (var row in NativeColumns(name, entry, layout, fields, identity, token))
                {
                    yield return row;
                }
            }
            else
            {
                yield return NativeTable(name, entry, layout, fields, identity);
            }
        }
    }

    /// <summary>Projects declared column rows.</summary>
    /// <param name="name">Table name.</param>
    /// <param name="entry">Captured entry.</param>
    /// <param name="layout">SQL layout.</param>
    /// <param name="fields">Column names.</param>
    /// <param name="identity">Durable table identity or snapshot-local relation identifier.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>Column metadata.</returns>
    private IEnumerable<object?[]> NativeColumns(string name, ITableState entry, SqlLayout? layout, string[] fields, long identity, CancellationToken token)
    {
        var (schema, relation) = SqlSchemaNames.Present(name);
        var schemaId = SchemaId(schema);
        var types = (entry as SqlView)?.DeclaredTypes(key => tables.GetValueOrDefault(key));
        for (var index = 0; index < fields.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            var column = layout?.Columns[index];
            var type = CatalogType(column, types, index);
            yield return [Catalog, 0, schema, schemaId, relation, identity, SqlQuotedNames.Decode(fields[index]), index, null, false,
                column?.DefaultLiteral, !(column?.Required == true || layout?.KeyColumns.Contains(fields[index]) == true),
                type.Name, CatalogTypeId(column, types, index, type), null, type.Precision, type.Radix, type.Scale];
        }
    }
}
