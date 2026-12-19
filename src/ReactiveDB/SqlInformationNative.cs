// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Native catalog relations over a captured catalog.</summary>
internal sealed partial class SqlInformation
{
    /// <summary>Recognizes catalog function sources without rewriting quoted literals.</summary>
    private static readonly Regex NativeRelation = new(
        @"'(?:[^']|'')*'|(?<prefix>\b(?:FROM|JOIN))\s+reactivedb_(?<kind>tables|columns)\s*\(\s*\)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
        TimeSpan.FromSeconds(1));

    /// <summary>Normalizes native functions into captured information sources.</summary>
    /// <param name="sql">Query text.</param>
    /// <param name="resolve">Captured resolver.</param>
    /// <returns>Query and resolver.</returns>
    internal static (string Sql, Func<string, ISqlSource> Resolve) PrepareNative(string sql, Func<string, ISqlSource> resolve) =>
        (NativeRelation.Replace(sql, static match => match.Groups["kind"].Success
            ? $"{match.Groups["prefix"].Value} information_schema.reactivedb_{match.Groups["kind"].Value}"
            : match.Value), resolve);

    /// <summary>Builds table metadata and counts visible rows.</summary>
    /// <param name="name">Table name.</param>
    /// <param name="entry">Captured entry.</param>
    /// <param name="layout">SQL layout.</param>
    /// <param name="fields">Column names.</param>
    /// <param name="identity">Snapshot ordinal.</param>
    /// <returns>Table metadata.</returns>
    private static object?[] NativeTable(string name, ITableState entry, SqlLayout? layout, string[] fields, int identity)
    {
        var count = entry.RowCount;

        var table = entry as SqlTable;
        var (schema, relation) = SqlSchemaNames.Split(name);
        return [Catalog, 0, schema, 0, relation, identity, null, null, false, SqlSchemaNames.IsTemporary(name),
            layout?.KeyColumns.Count > 0, count, fields.Length, table is null ? null : table.Indexes.Length + table.Lookups.Length + layout!.Positions.Length.CompareTo(0),
            layout?.CheckExpressions.Length, layout is null ? (entry as SqlView)?.Definition : $"CREATE TABLE {SqlSchemaNames.Display(name)} ({layout.Declaration})"];
    }

    /// <summary>Binds a native catalog projection.</summary>
    /// <param name="columns">Select column metadata.</param>
    /// <param name="statement">Query selection.</param>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>Bound result.</returns>
    private SqlResult BindNative(bool columns, Match statement, CancellationToken token)
    {
        var fields = columns
            ? "database_name database_oid schema_name schema_oid table_name table_oid column_name column_index comment internal column_default is_nullable data_type data_type_id "
            + "character_maximum_length numeric_precision numeric_precision_radix numeric_scale"
            : "database_name database_oid schema_name schema_oid table_name table_oid comment tags internal temporary has_primary_key estimated_size "
            + "column_count index_count check_constraint_count sql";
        var selectors = new Dictionary<string, Func<object?[], object?>>();
        foreach (var field in fields.Split(' '))
        {
            var index = selectors.Count;
            selectors.Add(field, row => row[index]);
        }

        return SqlExtensions.Bind(NativeRows(columns, token).ToAsyncEnumerable(), statement, selectors, token);
    }

    /// <summary>Enumerates metadata with shared snapshot ordinal object identifiers.</summary>
    /// <param name="columns">Select columns.</param>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>Metadata records.</returns>
    private IEnumerable<object?[]> NativeRows(bool columns, CancellationToken token)
    {
        string[] names = [.. tables.Keys];
        Array.Sort(names, StringComparer.Ordinal);
        for (var identity = 0; identity < names.Length; identity++)
        {
            token.ThrowIfCancellationRequested();
            var name = names[identity];
            var entry = tables[name];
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
    /// <param name="identity">Snapshot object ordinal.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>Column metadata.</returns>
    private IEnumerable<object?[]> NativeColumns(string name, ITableState entry, SqlLayout? layout, string[] fields, int identity, CancellationToken token)
    {
        var types = (entry as SqlView)?.DeclaredTypes(key => tables.GetValueOrDefault(key));
        for (var index = 0; index < fields.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            var column = layout?.Columns[index];
            var type = SqlTypeInfo.Field(column, types, index);
            yield return [Catalog, 0, SqlSchemaNames.Split(name).Schema, 0, SqlSchemaNames.Split(name).Name, identity, fields[index], index, null, false,
                column?.DefaultLiteral, !(column?.Required == true || layout?.KeyColumns.Contains(fields[index]) == true),
                type.Name, null, null, type.Precision, type.Radix, type.Scale];
        }
    }
}
