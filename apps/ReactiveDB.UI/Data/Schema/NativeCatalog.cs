// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Reads the catalog of a ReactiveDB database and its attachments. Definitions come from snapshots, because the catalog functions of a connection follow its USE statement.</summary>
/// <param name="databases">Gets the newest state of the database of the session, followed by its attachments.</param>
internal sealed class NativeCatalog(Func<IReadOnlyList<CatalogDatabase>> databases) : ICatalogSource
{
    /// <summary>Functions created by users. The engine also lists functions of loaded extensions, which are not part of the database.</summary>
    internal const string UserFunctions = "FROM reactivedb_functions() WHERE function_type IN ('macro', 'table_macro')";

    /// <summary>Column holding a sequence name.</summary>
    private const string SequenceField = "sequence_name";

    /// <summary>Column holding a function name.</summary>
    private const string FunctionField = "function_name";

    /// <summary>Functions created by users that meet a further condition.</summary>
    private const string Macros = $"{UserFunctions} AND";

    /// <inheritdoc/>
    public bool HasSchemas => true;

    /// <inheritdoc/>
    public async IAsyncEnumerable<CatalogItem> ScopesAsync(CatalogItem? parent, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var all = databases();
        var database = Find(all, CatalogScope.Of(parent));
        var schemas = await SchemasAsync(database, cancellationToken).ToListAsync(cancellationToken).ConfigureAwait(false);
        schemas.Sort(CompareSchemas);
        foreach (var schema in schemas)
        {
            yield return schema;
        }

        if (parent is { Kind: CatalogKind.Database })
        {
            yield break;
        }

        foreach (var attachment in all)
        {
            if (attachment.Name is { } name)
            {
                yield return new(CatalogKind.Database, name, null, null, name) { IsReadOnly = attachment.IsReadOnly };
            }
        }
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IAsyncEnumerable<CatalogItem> RelationsAsync(CatalogScope scope, CancellationToken cancellationToken) => Query(scope)(
        $"SELECT schema_name, table_name, estimated_size, sql FROM reactivedb_tables() WHERE {NativeReader.Where(scope, DraftRows.TableField)}",
        null,
        cancellationToken).Select(row => NativeReader.Relation(row, scope.Database));

    /// <inheritdoc/>
    public async ValueTask<CatalogCounts> CountAsync(CatalogScope scope, CancellationToken cancellationToken)
    {
        var query = Query(scope);
        var sequences = await CountAsync(query, $"FROM reactivedb_sequences() WHERE {NativeReader.Where(scope, SequenceField)}", cancellationToken).ConfigureAwait(false);
        return new(sequences, await CountAsync(query, $"{Macros} {NativeReader.Where(scope, FunctionField)}", cancellationToken).ConfigureAwait(false));
    }

    /// <inheritdoc/>
    public IAsyncEnumerable<CatalogItem> ProgramsAsync(CatalogScope scope, CatalogKind kind, CancellationToken cancellationToken)
    {
        var query = Query(scope);
        return kind is CatalogKind.Sequence
            ? query($"SELECT schema_name, sequence_name FROM reactivedb_sequences() WHERE {NativeReader.Where(scope, SequenceField)}", null, cancellationToken)
                .Select(row => new CatalogItem(kind, CatalogRow.Required(row, SequenceField), CatalogRow.Text(row, DraftRows.SchemaField), null, scope.Database))
            : query(MacroSql(scope), null, cancellationToken).Select(row => MacroText.Item(row, scope.Database));
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask ReadAsync(CatalogScope scope, ModelParts parts, ModelBuilder builder, CancellationToken cancellationToken) =>
        new NativeReader(Query(scope), scope, builder, cancellationToken).ReadAsync(parts);

    /// <inheritdoc/>
    public async ValueTask<List<CatalogItem>> SearchAsync(CatalogSearch search, int limit, CancellationToken cancellationToken)
    {
        var relations = new List<CatalogItem>();
        var columns = new List<CatalogItem>();
        foreach (var database in databases())
        {
            await SearchAsync(database, search, relations, columns, cancellationToken).ConfigureAwait(false);
        }

        return search.Select(relations, columns, limit);
    }

    /// <inheritdoc/>
    public async ValueTask<ReferenceGraph> ReferencesAsync(string? database, CancellationToken cancellationToken)
    {
        const string sql = "SELECT schema_name, object_name, referenced_schema_name, referenced_object_name FROM reactivedb_dependencies() WHERE dependency_type = 'FOREIGN KEY' ORDER BY 1, 2";
        var graph = new ReferenceGraph(true);
        await foreach (var row in Query(new(database))(sql, null, cancellationToken).ConfigureAwait(false))
        {
            graph.Add(
                new(CatalogKind.Table, CatalogRow.Required(row, "object_name"), CatalogRow.Text(row, DraftRows.SchemaField), null, database),
                new(CatalogKind.Table, CatalogRow.Required(row, "referenced_object_name"), CatalogRow.Text(row, "referenced_schema_name"), null, database));
        }

        return graph;
    }

    /// <inheritdoc/>
    public async ValueTask<List<DependentModel>?> DependentsAsync(CatalogScope scope, CancellationToken cancellationToken) =>
        await new NativeDependents(Query(scope), scope, cancellationToken).FindAsync().ConfigureAwait(false);

    /// <inheritdoc/>
    public async ValueTask<SequenceDetails?> SequenceAsync(CatalogItem item, CancellationToken cancellationToken)
    {
        var scope = CatalogScope.Of(item);
        var sql = $"SELECT * FROM reactivedb_sequences() WHERE {NativeReader.Where(scope, SequenceField)}";
        var row = await Query(scope)(sql, null, cancellationToken).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return row is null ? null : SequenceRow.Read(item, row, CatalogRow.Text(row, NativeReader.SqlField));
    }

    /// <inheritdoc/>
    public async ValueTask<RoutineDetails?> RoutineAsync(CatalogItem item, CancellationToken cancellationToken)
    {
        var scope = CatalogScope.Of(item);
        var rows = await Query(scope)(MacroSql(scope), null, cancellationToken).ToListAsync(cancellationToken).ConfigureAwait(false);
        return MacroText.Read(item, rows);
    }

    /// <summary>Creates the catalog of a ReactiveDB database.</summary>
    /// <param name="databases">Gets the newest state of the database of the session, followed by its attachments.</param>
    /// <returns>The catalog.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static SchemaCatalog Create(Func<IReadOnlyList<CatalogDatabase>> databases) => new(new NativeCatalog(databases));

    /// <summary>Selects the database of a scope.</summary>
    /// <param name="all">Databases of the session.</param>
    /// <param name="scope">Database, or the primary one.</param>
    /// <returns>The database.</returns>
    /// <exception cref="InvalidOperationException">The requested database is no longer attached.</exception>
    private static CatalogDatabase Find(IReadOnlyList<CatalogDatabase> all, CatalogScope scope)
    {
        foreach (var database in all)
        {
            if (string.Equals(database.Name, scope.Database, StringComparison.OrdinalIgnoreCase))
            {
                return database;
            }
        }

        throw new InvalidOperationException($"No database is attached as '{scope.Database}'. Refresh the explorer.");
    }

    /// <summary>Finds tables and columns of one database by name.</summary>
    /// <param name="database">Database.</param>
    /// <param name="search">Text to find.</param>
    /// <param name="relations">Receives matching tables and views.</param>
    /// <param name="columns">Receives matching columns.</param>
    /// <param name="cancellationToken">Stops the search.</param>
    /// <returns>Completion of the search.</returns>
    private static async ValueTask SearchAsync(
        CatalogDatabase database,
        CatalogSearch search,
        List<CatalogItem> relations,
        List<CatalogItem> columns,
        CancellationToken cancellationToken)
    {
        var tableSql = $"SELECT schema_name, table_name, estimated_size, sql FROM reactivedb_tables() WHERE strpos(lower(table_name), {SqlName.Literal(search.Text)}) > 0";
        await foreach (var row in database.Query(tableSql, null, cancellationToken).ConfigureAwait(false))
        {
            var relation = NativeReader.Relation(row, database.Name);
            relation = database.IsReadOnly ? relation with { IsReadOnly = true } : relation;
            Add(relations, relation, search, search.Owner.Length == 0 ? search.Owner : CatalogRow.Required(row, DraftRows.SchemaField));
        }

        var columnSql = $"SELECT schema_name, table_name, column_name, data_type FROM reactivedb_columns() WHERE strpos(lower(column_name), {SqlName.Literal(search.Text)}) > 0";
        await foreach (var row in database.Query(columnSql, null, cancellationToken).ConfigureAwait(false))
        {
            var table = CatalogRow.Required(row, DraftRows.TableField);
            var name = CatalogRow.Required(row, DraftRows.ColumnField);
            var column = new CatalogItem(CatalogKind.Column, name, CatalogRow.Text(row, DraftRows.SchemaField), CatalogRow.Text(row, "data_type"), database.Name);
            Add(columns, column with { Owner = table, IsReadOnly = database.IsReadOnly }, search, table);
        }
    }

    /// <summary>Writes the query for functions created by users.</summary>
    /// <param name="scope">Schema or function.</param>
    /// <returns>The query.</returns>
    private static string MacroSql(CatalogScope scope) =>
        $"SELECT schema_name, function_name, function_type, parameters, parameter_types, macro_definition, temporary {Macros} {NativeReader.Where(scope, FunctionField)}";

    /// <summary>Counts catalog rows.</summary>
    /// <param name="query">Snapshot query.</param>
    /// <param name="from">Source and condition.</param>
    /// <param name="cancellationToken">Stops the count.</param>
    /// <returns>The number of rows.</returns>
    private static async ValueTask<long> CountAsync(CatalogQuery query, string from, CancellationToken cancellationToken)
    {
        var row = await query($"SELECT count(*) AS total {from}", null, cancellationToken).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return row is null ? 0 : CatalogRow.Number(row, "total") ?? 0;
    }

    /// <summary>Lists the schemas of a snapshot, with the temporary one only when it holds something.</summary>
    /// <param name="database">Database.</param>
    /// <param name="cancellationToken">Stops discovery.</param>
    /// <returns>Schema entries.</returns>
    private static async IAsyncEnumerable<CatalogItem> SchemasAsync(CatalogDatabase database, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var row in database.Query("SELECT schema_name FROM reactivedb_schemas() WHERE internal = false", null, cancellationToken).ConfigureAwait(false))
        {
            var name = CatalogRow.Required(row, DraftRows.SchemaField);
            if (name is not NativeReader.TemporarySchema || await HasTemporaryAsync(database.Query, cancellationToken).ConfigureAwait(false))
            {
                yield return new(CatalogKind.Schema, name, name, null, database.Name) { IsReadOnly = database.IsReadOnly };
            }
        }
    }

    /// <summary>Compares schemas: the main one, those of the user by name, then the temporary one.</summary>
    /// <param name="left">First schema.</param>
    /// <param name="right">Second schema.</param>
    /// <returns>The order.</returns>
    private static int CompareSchemas(CatalogItem left, CatalogItem right)
    {
        var order = Order(left.Name).CompareTo(Order(right.Name));
        return order != 0 ? order : CatalogOrder.Compare(left, right);
    }

    /// <summary>Orders the main schema first and the temporary one last.</summary>
    /// <param name="schema">Schema name.</param>
    /// <returns>The group.</returns>
    private static int Order(string schema)
    {
        const int last = 2;
        return schema switch { NativeReader.MainSchema => 0, NativeReader.TemporarySchema => last, _ => 1 };
    }

    /// <summary>Reports whether temporary objects exist.</summary>
    /// <param name="query">Snapshot query.</param>
    /// <param name="cancellationToken">Stops the check.</param>
    /// <returns>Whether the temporary schema holds something.</returns>
    private static async ValueTask<bool> HasTemporaryAsync(CatalogQuery query, CancellationToken cancellationToken)
    {
        var where = NativeReader.Where(new(null, NativeReader.TemporarySchema), string.Empty);
        return await CountAsync(query, $"FROM reactivedb_tables() WHERE {where}", cancellationToken).ConfigureAwait(false) != 0
            || await CountAsync(query, $"{Macros} {where}", cancellationToken).ConfigureAwait(false) != 0;
    }

    /// <summary>Adds a match whose owner also matches.</summary>
    /// <param name="found">Destination.</param>
    /// <param name="item">Entry whose name matches.</param>
    /// <param name="search">Text to find.</param>
    /// <param name="owner">Schema or table.</param>
    private static void Add(List<CatalogItem> found, CatalogItem item, CatalogSearch search, string owner)
    {
        if (search.Matches(owner, item.Name))
        {
            found.Add(item);
        }
    }

    /// <summary>Selects the snapshot that describes a database.</summary>
    /// <param name="scope">Database, or the primary one.</param>
    /// <returns>The query.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private CatalogQuery Query(CatalogScope scope) => Find(databases(), scope).Query;
}
