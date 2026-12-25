// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Reads the catalog of a database server through normalized queries.</summary>
/// <param name="query">Runs a query.</param>
/// <param name="queries">Creates the queries for a scope and server version.</param>
/// <param name="versionSql">Query that returns the server version as <c>name</c>, or null when it does not matter.</param>
/// <param name="quote">Quotes names in constraints, or null when the server writes them itself.</param>
internal sealed class ServerCatalog(
    CatalogQuery query,
    Func<CatalogScope, string, CatalogQueries> queries,
    string? versionSql,
    Func<string, string>? quote) : ICatalogSource
{
    /// <summary>Column holding a name.</summary>
    private const string NameField = "name";

    /// <summary>Column holding the arguments that identify a routine.</summary>
    private const string ArgumentsField = "arguments";

    /// <summary>Column holding the number that tells overloaded routines apart.</summary>
    private const string IdentityField = "identity";

    /// <summary>Column holding a result type.</summary>
    private const string ReturnsField = "returns";

    /// <summary>Start of the column that holds an original definition.</summary>
    private const string OriginalPrefix = "Create ";

    /// <summary>Server version, once it is known.</summary>
    private string? _version = versionSql is null ? string.Empty : null;

    /// <inheritdoc/>
    public bool HasSchemas => true;

    /// <inheritdoc/>
    public async IAsyncEnumerable<CatalogItem> ScopesAsync(CatalogItem? parent, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var scope = CatalogScope.Of(parent);
        var sql = await QueriesAsync(scope, cancellationToken).ConfigureAwait(false);
        await foreach (var row in query(sql.Schemas, null, cancellationToken).ConfigureAwait(false))
        {
            var name = CatalogRow.Required(row, NameField);
            yield return new(CatalogKind.Schema, name, name, null, scope.Database);
        }

        if (parent is { Kind: CatalogKind.Database } || sql.Databases is not { } databases)
        {
            yield break;
        }

        await foreach (var row in query(databases, null, cancellationToken).ConfigureAwait(false))
        {
            var name = CatalogRow.Required(row, NameField);
            yield return new(CatalogKind.Database, name, null, null, name) { IsReadOnly = true };
        }
    }

    /// <inheritdoc/>
    public async IAsyncEnumerable<CatalogItem> RelationsAsync(CatalogScope scope, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var sql = await QueriesAsync(scope, cancellationToken).ConfigureAwait(false);
        await foreach (var row in query(sql.Relations, Parameters(scope), cancellationToken).ConfigureAwait(false))
        {
            yield return Relation(row, scope.Database) with { Rows = CatalogRow.Number(row, "estimated_rows"), IsEstimate = true };
        }
    }

    /// <inheritdoc/>
    public async ValueTask<CatalogCounts> CountAsync(CatalogScope scope, CancellationToken cancellationToken)
    {
        var sql = await QueriesAsync(scope, cancellationToken).ConfigureAwait(false);
        var row = await query(sql.Counts, Parameters(scope), cancellationToken).FirstOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return row is null ? default : new(CatalogRow.Number(row, "sequences") ?? 0, CatalogRow.Number(row, "routines") ?? 0);
    }

    /// <inheritdoc/>
    public async IAsyncEnumerable<CatalogItem> ProgramsAsync(CatalogScope scope, CatalogKind kind, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var sql = await QueriesAsync(scope, cancellationToken).ConfigureAwait(false);
        await foreach (var row in query(kind is CatalogKind.Sequence ? sql.Sequences : sql.Routines, Parameters(scope), cancellationToken).ConfigureAwait(false))
        {
            yield return kind is CatalogKind.Sequence
                ? new(kind, CatalogRow.Required(row, NameField), scope.Schema, CatalogRow.Text(row, "owner"), scope.Database)
                : Routine(row, scope);
        }
    }

    /// <inheritdoc/>
    public async ValueTask ReadAsync(CatalogScope scope, ModelParts parts, ModelBuilder builder, CancellationToken cancellationToken)
    {
        var sql = await QueriesAsync(scope, cancellationToken).ConfigureAwait(false);
        builder.Quote = quote;
        if ((parts & ModelParts.Tables) != 0)
        {
            await foreach (var row in query(sql.Tables, Parameters(scope), cancellationToken).ConfigureAwait(false))
            {
                DraftRows.AddTable(builder, scope.Database, row);
                builder.Count();
            }
        }

        (ModelParts Part, string? Sql, Action<TableDraft, IReadOnlyDictionary<string, object?>> Add)[] reads =
        [
            (ModelParts.Tables, sql.Views, DraftRows.AddDefinition),
            (ModelParts.Columns, sql.Columns, DraftRows.AddColumn),
            (ModelParts.Keys, sql.Keys, DraftRows.AddKey),
            (ModelParts.Checks, sql.Checks, DraftRows.AddCheck),
            (ModelParts.ForeignKeys, sql.ForeignKeys, DraftRows.AddReference),
            (ModelParts.ForeignKeys, sql.Actions, DraftRows.AddActions),
            (sql.Keys is null ? ModelParts.Keys | ModelParts.Indexes : ModelParts.Indexes, sql.Indexes, DraftRows.AddIndex),
            (ModelParts.Triggers, sql.Triggers, DraftRows.AddTrigger),
        ];
        foreach (var (part, text, add) in reads)
        {
            if ((parts & part) != 0 && text is not null)
            {
                await AddAsync(text, scope, builder, add, cancellationToken).ConfigureAwait(false);
            }
        }

        if (scope.Name is not null && sql.Original is { } original && (parts & ModelParts.Tables) != 0)
        {
            await ReadOriginalAsync(builder, original, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <inheritdoc/>
    public async ValueTask<List<CatalogItem>> SearchAsync(CatalogSearch search, int limit, CancellationToken cancellationToken)
    {
        var sql = await QueriesAsync(CatalogScope.Primary, cancellationToken).ConfigureAwait(false);
        var found = new List<CatalogItem>();
        await foreach (var row in query(sql.FindRelations, Parameters(search, limit), cancellationToken).ConfigureAwait(false))
        {
            found.Add(Relation(row, null));
        }

        if (found.Count >= limit)
        {
            return found;
        }

        await foreach (var row in query(sql.FindColumns, Parameters(search, limit - found.Count), cancellationToken).ConfigureAwait(false))
        {
            found.Add(new(CatalogKind.Column, CatalogRow.Required(row, DraftRows.ColumnField), CatalogRow.Text(row, DraftRows.SchemaField), CatalogRow.Text(row, "data_type"))
            {
                Owner = CatalogRow.Text(row, DraftRows.TableField),
            });
        }

        return found;
    }

    /// <inheritdoc/>
    public async ValueTask<ReferenceGraph> ReferencesAsync(string? database, CancellationToken cancellationToken)
    {
        var sql = await QueriesAsync(new(database), cancellationToken).ConfigureAwait(false);

        // Servers list the exact names, and some tell names apart that differ only in their capital letters.
        var graph = new ReferenceGraph(false);
        await foreach (var row in query(sql.References, null, cancellationToken).ConfigureAwait(false))
        {
            graph.Add(
                new(CatalogKind.Table, CatalogRow.Required(row, DraftRows.TableField), CatalogRow.Text(row, DraftRows.SchemaField), null, database),
                new(CatalogKind.Table, CatalogRow.Required(row, "ref_table"), CatalogRow.Text(row, "ref_schema"), null, database));
        }

        return graph;
    }

    /// <inheritdoc/>
    public async ValueTask<List<DependentModel>?> DependentsAsync(CatalogScope scope, CancellationToken cancellationToken)
    {
        var sql = await QueriesAsync(scope, cancellationToken).ConfigureAwait(false);
        var found = new List<DependentModel>();
        await foreach (var row in query(sql.Dependents, Parameters(scope), cancellationToken).ConfigureAwait(false))
        {
            // A catalog that does not know the used columns returns the text of the entry.
            if (scope.Column is { } column && CatalogRow.Text(row, DraftRows.DefinitionField) is { } text && !SqlExpression.ReadsColumn(text, column))
            {
                continue;
            }

            var type = CatalogRow.Required(row, DraftRows.TypeField);
            var name = CatalogRow.Required(row, NameField);
            var schema = CatalogRow.Text(row, DraftRows.SchemaField);
            var item = type switch
            {
                "COLUMN" => new CatalogItem(CatalogKind.Column, name, schema, null, scope.Database) { Owner = CatalogRow.Text(row, "owner") },
                "ROUTINE" => new CatalogItem(CatalogKind.Routine, name, schema, null, scope.Database),
                _ => CatalogEntries.Relation(name, schema, scope.Database, type),
            };
            found.Add(new(item, Kind(CatalogRow.Text(row, "reason")), CatalogRow.Text(row, "detail")));
        }

        return found;
    }

    /// <inheritdoc/>
    public async ValueTask<SequenceDetails?> SequenceAsync(CatalogItem item, CancellationToken cancellationToken)
    {
        var scope = CatalogScope.Of(item);
        var sql = await QueriesAsync(scope, cancellationToken).ConfigureAwait(false);
        await foreach (var row in query(sql.Sequence ?? sql.Sequences, Parameters(scope), cancellationToken).ConfigureAwait(false))
        {
            if (sql.Sequence is null && CatalogRow.Text(row, NameField) != item.Name)
            {
                continue;
            }

            var definition = CatalogRow.Text(row, DraftRows.DefinitionField)
                ?? await OriginalAsync(item, sql.Original, cancellationToken).ConfigureAwait(false);
            return SequenceRow.Read(item, row, definition);
        }

        return null;
    }

    /// <inheritdoc/>
    public async ValueTask<RoutineDetails?> RoutineAsync(CatalogItem item, CancellationToken cancellationToken)
    {
        var scope = CatalogScope.Of(item);
        var sql = await QueriesAsync(scope, cancellationToken).ConfigureAwait(false);
        await foreach (var row in query(sql.Routines, Parameters(scope), cancellationToken).ConfigureAwait(false))
        {
            if (CatalogRow.Text(row, NameField) != item.Name || (item.Arguments is { } arguments && CatalogRow.Text(row, ArgumentsField) != arguments))
            {
                continue;
            }

            var definition = CatalogRow.Text(row, DraftRows.DefinitionField)
                ?? await OriginalAsync(item, sql.Original, cancellationToken).ConfigureAwait(false);
            var parameters = await ParametersAsync(sql.Parameters, row, scope, cancellationToken).ConfigureAwait(false);
            parameters = definition is null ? parameters : sql.Defaults?.Invoke(parameters, definition) ?? parameters;
            var note = definition is null ? "The server does not show the text of this function to your account." : null;
            return new(Routine(row, scope), parameters, CatalogRow.Text(row, ReturnsField), CatalogRow.Text(row, "language"), definition, note);
        }

        return null;
    }

    /// <summary>Creates a table or view entry.</summary>
    /// <param name="row">Catalog row.</param>
    /// <param name="database">Other database, or null.</param>
    /// <returns>The entry.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static CatalogItem Relation(IReadOnlyDictionary<string, object?> row, string? database) => CatalogEntries.Relation(
        CatalogRow.Required(row, DraftRows.TableField),
        CatalogRow.Text(row, DraftRows.SchemaField),
        database,
        CatalogRow.Required(row, DraftRows.TypeField));

    /// <summary>Creates a routine entry.</summary>
    /// <param name="row">Catalog row.</param>
    /// <param name="scope">Schema.</param>
    /// <returns>The entry.</returns>
    private static CatalogItem Routine(IReadOnlyDictionary<string, object?> row, CatalogScope scope)
    {
        var type = CatalogRow.Text(row, DraftRows.TypeField);
        var arguments = CatalogRow.Text(row, ArgumentsField);
        var subtype = type is "FUNCTION" ? null : type;
        var returns = CatalogRow.Text(row, ReturnsField) is { } result ? $"returns {result}" : CatalogEntries.Sentence(subtype);
        var detail = arguments is null ? returns : $"({arguments}) {returns}".TrimEnd();
        return new(CatalogKind.Routine, CatalogRow.Required(row, NameField), scope.Schema, detail, scope.Database) { Subtype = subtype, Arguments = arguments };
    }

    /// <summary>Reads how an entry depends on another.</summary>
    /// <param name="reason">Catalog text.</param>
    /// <returns>The kind.</returns>
    private static DependencyKind Kind(string? reason) => reason switch
    {
        "FOREIGN KEY" => DependencyKind.ForeignKey,
        "DEFAULT" => DependencyKind.Default,
        "INHERITS" => DependencyKind.Inheritance,
        "ROUTINE" => DependencyKind.Routine,
        "COMPUTED" => DependencyKind.Computed,
        "CHECK" => DependencyKind.Check,
        _ => DependencyKind.View,
    };

    /// <summary>Creates the values of a scope.</summary>
    /// <param name="scope">Schema and names.</param>
    /// <returns>Values by marker.</returns>
    private static Dictionary<string, object?> Parameters(CatalogScope scope)
    {
        var values = new Dictionary<string, object?>(StringComparer.Ordinal);
        (string Marker, string? Value)[] parts = [("@schema", scope.Schema), ("@name", scope.Name), ("@column", scope.Column)];
        foreach (var (marker, value) in parts)
        {
            if (value is not null)
            {
                values.Add(marker, value);
            }
        }

        scope.AddTables(values);
        return values;
    }

    /// <summary>Creates the values of a search.</summary>
    /// <param name="search">Text to find.</param>
    /// <param name="limit">Most entries to return.</param>
    /// <returns>Values by marker.</returns>
    private static Dictionary<string, object?> Parameters(CatalogSearch search, int limit) =>
        new(StringComparer.Ordinal) { ["@owner"] = search.Owner, ["@text"] = search.Text, ["@limit"] = limit };

    /// <summary>Creates the queries for a scope, asking for the server version once.</summary>
    /// <param name="scope">Database, schema or entry.</param>
    /// <param name="cancellationToken">Stops the version query.</param>
    /// <returns>The queries.</returns>
    private async ValueTask<CatalogQueries> QueriesAsync(CatalogScope scope, CancellationToken cancellationToken)
    {
        if (_version is null)
        {
            var version = string.Empty;
            await foreach (var row in query(versionSql!, null, cancellationToken).ConfigureAwait(false))
            {
                version = CatalogRow.Required(row, NameField);
            }

            _version = version;
        }

        return queries(scope, _version);
    }

    /// <summary>Stores the rows of one query in the tables that they belong to.</summary>
    /// <param name="sql">Query.</param>
    /// <param name="scope">Scope of the read.</param>
    /// <param name="builder">Destination.</param>
    /// <param name="add">Stores one row.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Completion of the read.</returns>
    private async ValueTask AddAsync(
        string sql,
        CatalogScope scope,
        ModelBuilder builder,
        Action<TableDraft, IReadOnlyDictionary<string, object?>> add,
        CancellationToken cancellationToken)
    {
        await foreach (var row in query(sql, Parameters(scope), cancellationToken).ConfigureAwait(false))
        {
            if (builder.Find(CatalogRow.Text(row, DraftRows.SchemaField), CatalogRow.Required(row, DraftRows.TableField)) is { } draft)
            {
                add(draft, row);
            }

            builder.Count();
        }
    }

    /// <summary>Replaces assembled definitions with the statements that the server stores.</summary>
    /// <param name="builder">Tables that were read.</param>
    /// <param name="original">Creates the statement that returns a definition.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Completion of the read.</returns>
    private async ValueTask ReadOriginalAsync(ModelBuilder builder, Func<CatalogItem, string?> original, CancellationToken cancellationToken)
    {
        foreach (var draft in builder.Drafts)
        {
            // The definition of a view with missing tables cannot be shown.
            var text = draft.Columns.Count == 0 ? null : await OriginalAsync(draft.Item, original, cancellationToken).ConfigureAwait(false);
            if (text is null)
            {
                continue;
            }

            draft.Definition = text;
            draft.HasCompleteDefinition = true;
        }
    }

    /// <summary>Reads the statement that the server stores for one entry.</summary>
    /// <param name="item">Catalog entry.</param>
    /// <param name="original">Creates the statement that returns the definition, or null.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The definition, or null when the account may not see it.</returns>
    private async ValueTask<string?> OriginalAsync(CatalogItem item, Func<CatalogItem, string?>? original, CancellationToken cancellationToken)
    {
        if (original?.Invoke(item) is not { } sql)
        {
            return null;
        }

        await foreach (var row in query(sql, null, cancellationToken).ConfigureAwait(false))
        {
            foreach (var (name, _) in row)
            {
                if (!name.StartsWith(OriginalPrefix, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                return Qualify(CatalogRow.Text(row, name), item);
            }
        }

        return null;
    }

    /// <summary>Adds the schema to the name in a stored definition, which omits it.</summary>
    /// <param name="definition">Definition, or null.</param>
    /// <param name="item">Catalog entry.</param>
    /// <returns>The definition with a qualified name.</returns>
    private string? Qualify(string? definition, CatalogItem item)
    {
        if (definition is null || quote is null || item.Schema is not { } schema)
        {
            return definition;
        }

        var name = $" {quote(item.Name)}";
        var start = definition.IndexOf(name, StringComparison.Ordinal);
        return start < 0 ? definition : definition.Insert(start + 1, $"{quote(schema)}.");
    }

    /// <summary>Reads the parameters of one routine.</summary>
    /// <param name="sql">Query.</param>
    /// <param name="routine">Catalog row of the routine, whose identity tells overloads apart.</param>
    /// <param name="scope">Schema and routine name.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>Parameters in order.</returns>
    private async ValueTask<List<ParameterModel>> ParametersAsync(
        string sql,
        IReadOnlyDictionary<string, object?> routine,
        CatalogScope scope,
        CancellationToken cancellationToken)
    {
        var parameters = new List<ParameterModel>();
        var identity = CatalogRow.Text(routine, IdentityField);
        await foreach (var row in query(sql, Parameters(scope), cancellationToken).ConfigureAwait(false))
        {
            if (CatalogRow.Text(row, IdentityField) == identity)
            {
                parameters.Add(new(
                    CatalogRow.Required(row, NameField),
                    CatalogRow.Required(row, "data_type"),
                    CatalogRow.Required(row, "mode"),
                    CatalogRow.Text(row, "default_value")));
            }
        }

        return parameters;
    }
}
