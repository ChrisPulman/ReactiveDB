// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data.Common;
using System.Runtime.CompilerServices;

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Reads the catalog of a SQLite file, its temporary objects and its attached files. SQLite has no schemas, so tables are listed at once.</summary>
/// <param name="query">Runs a query on a connection that holds the attachments.</param>
internal sealed class SqliteCatalog(CatalogQuery query) : ICatalogSource
{
    /// <summary>Marker of the database.</summary>
    internal const string DatabaseMarker = "@database";

    /// <summary>Marker of the table.</summary>
    internal const string NameMarker = "@name";

    /// <summary>Name of the opened file.</summary>
    private const string Main = "main";

    /// <summary>Name of the temporary database.</summary>
    private const string Temporary = "temp";

    /// <summary>Column holding a name.</summary>
    private const string NameField = "name";

    /// <summary>Column holding the name of a database.</summary>
    private const string DatabaseField = "database_name";

    /// <summary>Marker of the largest number of results.</summary>
    private const string LimitMarker = "@limit";

    /// <inheritdoc/>
    public bool HasSchemas => false;

    /// <inheritdoc/>
    public async IAsyncEnumerable<CatalogItem> ScopesAsync(CatalogItem? parent, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (parent is { Kind: CatalogKind.Database })
        {
            yield break;
        }

        const string sql = $"""
            SELECT d.name FROM pragma_database_list AS d WHERE d.name <> '{Main}'
              AND (d.name <> '{Temporary}' OR EXISTS (SELECT 1 FROM pragma_table_list AS l WHERE l.schema = '{Temporary}' AND {SqliteReader.Visible})) ORDER BY d.seq
            """;
        await foreach (var row in query(sql, null, cancellationToken).ConfigureAwait(false))
        {
            var name = CatalogRow.Required(row, NameField);
            yield return new(CatalogKind.Database, name, null, null, name);
        }
    }

    /// <inheritdoc/>
    public IAsyncEnumerable<CatalogItem> RelationsAsync(CatalogScope scope, CancellationToken cancellationToken)
    {
        const string sql = $"SELECT l.name AS table_name, {SqliteReader.Type} FROM pragma_table_list AS l WHERE l.schema = {DatabaseMarker} AND {SqliteReader.Visible}";
        return query(sql, Parameters(scope), cancellationToken).Select(row => Relation(row, scope.Database));
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<CatalogCounts> CountAsync(CatalogScope scope, CancellationToken cancellationToken) => ValueTask.FromResult(default(CatalogCounts));

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public IAsyncEnumerable<CatalogItem> ProgramsAsync(CatalogScope scope, CatalogKind kind, CancellationToken cancellationToken) => AsyncEnumerable.Empty<CatalogItem>();

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask ReadAsync(CatalogScope scope, ModelParts parts, ModelBuilder builder, CancellationToken cancellationToken) =>
        new SqliteReader(query, scope, builder, cancellationToken).ReadAsync(parts);

    /// <inheritdoc/>
    public async ValueTask<List<CatalogItem>> SearchAsync(CatalogSearch search, int limit, CancellationToken cancellationToken)
    {
        const string sql = $"""
            SELECT l.schema AS {DatabaseField}, l.name AS table_name, {SqliteReader.Type} FROM pragma_table_list AS l
            WHERE {SqliteReader.Visible} AND instr(lower(l.schema), @owner) > 0 AND instr(lower(l.name), @text) > 0
            ORDER BY instr(lower(l.name), @text), length(l.name), l.name, l.schema LIMIT {LimitMarker}
            """;
        var values = new Dictionary<string, object?>(StringComparer.Ordinal) { ["@owner"] = search.Owner, ["@text"] = search.Text, [LimitMarker] = limit };
        var found = await query(sql, values, cancellationToken).Select(static row => Relation(row, Database(row))).ToListAsync(cancellationToken).ConfigureAwait(false);
        if (found.Count >= limit)
        {
            return found;
        }

        values[LimitMarker] = limit - found.Count;
        try
        {
            found.AddRange(await SearchColumnsAsync(SqliteReader.Visible, values, cancellationToken).ConfigureAwait(false));
        }
        catch (DbException)
        {
            // One view that refers to a missing table makes the whole query fail, so views are left out.
            found.AddRange(await SearchColumnsAsync($"{SqliteReader.Visible} AND l.type = 'table'", values, cancellationToken).ConfigureAwait(false));
        }

        return found;
    }

    /// <inheritdoc/>
    public async ValueTask<ReferenceGraph> ReferencesAsync(string? database, CancellationToken cancellationToken)
    {
        const string sql = $"""
            SELECT l.name AS table_name, f."table" AS ref_table FROM pragma_table_list AS l JOIN pragma_foreign_key_list(l.name, l.schema) AS f
            WHERE l.schema = {DatabaseMarker} AND l.type = 'table' ORDER BY l.name
            """;
        var graph = new ReferenceGraph(true);
        await foreach (var row in query(sql, Parameters(new(database)), cancellationToken).ConfigureAwait(false))
        {
            graph.Add(
                new(CatalogKind.Table, CatalogRow.Required(row, DraftRows.TableField), null, null, database),
                new(CatalogKind.Table, CatalogRow.Required(row, "ref_table"), null, null, database));
        }

        return graph;
    }

    /// <inheritdoc/>
    public async ValueTask<List<DependentModel>?> DependentsAsync(CatalogScope scope, CancellationToken cancellationToken)
    {
        var found = new List<DependentModel>();
        await AddReferencesAsync(found, scope, cancellationToken).ConfigureAwait(false);
        var sql = $"""
            SELECT m.type, m.name, m.sql AS definition FROM {Master(scope.Database)} AS m
            WHERE m.type IN ('view', 'trigger') AND m.name <> {NameMarker} AND m.tbl_name <> {NameMarker} ORDER BY m.type DESC, m.name
            """;
        await foreach (var row in query(sql, Parameters(scope), cancellationToken).ConfigureAwait(false))
        {
            var text = CatalogRow.Text(row, DraftRows.DefinitionField);
            if (!SqlExpression.Mentions(text, scope.Name ?? string.Empty) || (scope.Column is { } column && !SqlExpression.ReadsColumn(text, column)))
            {
                continue;
            }

            var isView = CatalogRow.Text(row, DraftRows.TypeField) is "view";
            var item = new CatalogItem(isView ? CatalogKind.View : CatalogKind.Trigger, CatalogRow.Required(row, NameField), null, null, scope.Database);
            found.Add(new(item, isView ? DependencyKind.View : DependencyKind.Trigger));
        }

        return found;
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<SequenceDetails?> SequenceAsync(CatalogItem item, CancellationToken cancellationToken) => ValueTask.FromResult<SequenceDetails?>(null);

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public ValueTask<RoutineDetails?> RoutineAsync(CatalogItem item, CancellationToken cancellationToken) => ValueTask.FromResult<RoutineDetails?>(null);

    /// <summary>Creates the catalog of a SQLite database.</summary>
    /// <param name="query">Runs a query on a connection that holds the attachments.</param>
    /// <returns>The catalog.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static SchemaCatalog Create(CatalogQuery query) => new(new SqliteCatalog(query));

    /// <summary>Creates a table or view entry.</summary>
    /// <param name="row">Catalog row.</param>
    /// <param name="database">Attached database, or null.</param>
    /// <returns>The entry.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static CatalogItem Relation(IReadOnlyDictionary<string, object?> row, string? database) =>
        CatalogEntries.Relation(CatalogRow.Required(row, DraftRows.TableField), null, database, CatalogRow.Required(row, DraftRows.TypeField));

    /// <summary>Creates the values of a scope.</summary>
    /// <param name="scope">Database and table.</param>
    /// <returns>Values by marker.</returns>
    internal static Dictionary<string, object?> Parameters(CatalogScope scope)
    {
        var values = new Dictionary<string, object?>(StringComparer.Ordinal) { [DatabaseMarker] = scope.Database ?? Main };
        if (scope.Name is { } name)
        {
            values.Add(NameMarker, name);
        }

        scope.AddTables(values);
        return values;
    }

    /// <summary>Names the stored definitions of a database.</summary>
    /// <param name="database">Attached database, or null.</param>
    /// <returns>The SQL name.</returns>
    internal static string Master(string? database) => $"{SqlName.Quote(database ?? Main, '"', '"')}.sqlite_schema";

    /// <summary>Reads the database of a found entry.</summary>
    /// <param name="row">Catalog row.</param>
    /// <returns>The attached database, or null for the opened file.</returns>
    private static string? Database(IReadOnlyDictionary<string, object?> row) => CatalogRow.Text(row, DatabaseField) is { } name and not Main ? name : null;

    /// <summary>Finds tables whose foreign keys point to an entry.</summary>
    /// <param name="found">Destination.</param>
    /// <param name="scope">Table or column.</param>
    /// <param name="cancellationToken">Stops the search.</param>
    /// <returns>Completion of the search.</returns>
    private async ValueTask AddReferencesAsync(List<DependentModel> found, CatalogScope scope, CancellationToken cancellationToken)
    {
        const string sql = $"""
            SELECT l.name AS table_name, f.id, f."from" AS column_name,
              COALESCE(f."to", (SELECT p.name FROM pragma_table_xinfo({NameMarker}, {DatabaseMarker}) AS p WHERE p.pk = f.seq + 1)) AS ref_column
            FROM pragma_table_list AS l JOIN pragma_foreign_key_list(l.name, l.schema) AS f
            WHERE l.schema = {DatabaseMarker} AND l.type = 'table' AND f."table" = {NameMarker} COLLATE NOCASE AND l.name <> {NameMarker} COLLATE NOCASE
            ORDER BY l.name, f.id DESC, f.seq
            """;
        await foreach (var row in query(sql, Parameters(scope), cancellationToken).ConfigureAwait(false))
        {
            if (scope.Column is not null && !scope.Column.Equals(CatalogRow.Text(row, "ref_column"), StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var item = new CatalogItem(CatalogKind.Table, CatalogRow.Required(row, DraftRows.TableField), null, null, scope.Database);
            if (found.Count == 0 || found[^1].Item != item)
            {
                found.Add(new(item, DependencyKind.ForeignKey, CatalogRow.Text(row, DraftRows.ColumnField)));
            }
        }
    }

    /// <summary>Finds columns by name.</summary>
    /// <param name="where">Tables to search.</param>
    /// <param name="values">Search values.</param>
    /// <param name="cancellationToken">Stops the search.</param>
    /// <returns>Column entries, best matches first.</returns>
    private ValueTask<List<CatalogItem>> SearchColumnsAsync(string where, Dictionary<string, object?> values, CancellationToken cancellationToken)
    {
        var sql = $"""
            SELECT l.schema AS {DatabaseField}, l.name AS table_name, c.name AS column_name, c.type AS data_type FROM pragma_table_list AS l JOIN pragma_table_xinfo(l.name, l.schema) AS c
            WHERE {where} AND c.hidden <> 1 AND instr(lower(l.name), @owner) > 0 AND instr(lower(c.name), @text) > 0
            ORDER BY instr(lower(c.name), @text), length(c.name), c.name, l.name, l.schema, c.cid LIMIT {LimitMarker}
            """;
        return query(sql, values, cancellationToken).Select(static row =>
        {
            var type = CatalogRow.Required(row, SqliteReader.TypeField);
            return new CatalogItem(CatalogKind.Column, CatalogRow.Required(row, DraftRows.ColumnField), null, type.Length == 0 ? null : type, Database(row))
            {
                Owner = CatalogRow.Text(row, DraftRows.TableField),
            };
        }).ToListAsync(cancellationToken);
    }
}
