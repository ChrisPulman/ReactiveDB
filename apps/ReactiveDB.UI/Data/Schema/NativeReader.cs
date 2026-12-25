// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Reads table definitions of a ReactiveDB snapshot.</summary>
/// <param name="query">Queries one snapshot, so that all facts belong together.</param>
/// <param name="scope">Database, schema or table.</param>
/// <param name="builder">Receives the facts.</param>
/// <param name="cancellationToken">Stops the read.</param>
internal sealed class NativeReader(CatalogQuery query, CatalogScope scope, ModelBuilder builder, CancellationToken cancellationToken)
{
    /// <summary>Schema that is never written in statements.</summary>
    internal const string MainSchema = "main";

    /// <summary>Schema of temporary objects.</summary>
    internal const string TemporarySchema = "temp";

    /// <summary>Column holding statement text.</summary>
    internal const string SqlField = "sql";

    /// <summary>Column holding referencing or key columns.</summary>
    private const string ColumnsField = "constraint_column_names";

    /// <summary>Column holding a declared type.</summary>
    private const string TypeField = "data_type";

    /// <summary>Character that the engine puts between a schema and a name in stored text.</summary>
    private const char StoredSeparator = '\u2040';

    /// <summary>Text of each table with its constraint names.</summary>
    private readonly Dictionary<TableDraft, StoredTable> _texts = [];

    /// <summary>Restores the dots that the engine replaces in stored text.</summary>
    /// <param name="text">Stored text, or null.</param>
    /// <returns>Text that can be run again.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string? Clean(string? text) => text?.Replace(StoredSeparator, '.');

    /// <summary>Writes the condition of a scope.</summary>
    /// <param name="scope">Schema or entry.</param>
    /// <param name="column">Column holding the entry name.</param>
    /// <returns>The condition. A name comparison alone would find entries of other schemas.</returns>
    internal static string Where(CatalogScope scope, string column)
    {
        var schema = scope.Schema is null ? null : $" AND schema_name = {SqlName.Literal(scope.Schema)}";
        if (scope.Tables.Count == 0)
        {
            return $"{(scope.Name is null ? "TRUE" : $"{column} = {SqlName.Literal(scope.Name)}")}{schema}";
        }

        var tables = string.Join(" OR ", SqlList.Map(scope.Tables, table => $"({column} = {SqlName.Literal(table.Name)} AND schema_name = {SqlName.Literal(table.Schema ?? MainSchema)})"));
        return $"({tables}){schema}";
    }

    /// <summary>Creates a table or view entry.</summary>
    /// <param name="row">Row of <c>reactivedb_tables()</c>.</param>
    /// <param name="database">Attached database, or null.</param>
    /// <returns>The entry. Only views have no row count, and only tables created by an application have no text.</returns>
    internal static CatalogItem Relation(IReadOnlyDictionary<string, object?> row, string? database)
    {
        var rows = CatalogRow.Number(row, "estimated_size");
        var kind = rows is null ? "VIEW" : "TABLE";
        var type = rows is not null && row.ContainsKey(SqlField) && CatalogRow.Text(row, SqlField) is null ? CatalogEntries.ApplicationTable : kind;
        return CatalogEntries.Relation(CatalogRow.Required(row, DraftRows.TableField), CatalogRow.Text(row, DraftRows.SchemaField), database, type) with { Rows = rows };
    }

    /// <summary>Reads tables and views.</summary>
    /// <param name="parts">Facts to read.</param>
    /// <returns>Completion of the read.</returns>
    internal async ValueTask ReadAsync(ModelParts parts)
    {
        const ModelParts constraints = ModelParts.Keys | ModelParts.ForeignKeys | ModelParts.Checks;
        await ReadTablesAsync((parts & ModelParts.Tables) != 0).ConfigureAwait(false);
        if ((parts & ModelParts.Columns) != 0)
        {
            await ReadColumnsAsync().ConfigureAwait(false);
            await DescribeViewAsync().ConfigureAwait(false);
        }

        if ((parts & constraints) != 0)
        {
            await ReadConstraintsAsync(parts).ConfigureAwait(false);
        }

        if ((parts & ModelParts.Indexes) != 0)
        {
            await ReadIndexesAsync().ConfigureAwait(false);
        }
    }

    /// <summary>Writes the statement that creates a view. Its stored text omits the column names given by the user.</summary>
    /// <param name="draft">View with its columns.</param>
    /// <param name="sql">Stored query.</param>
    /// <returns>The statement.</returns>
    private static string View(TableDraft draft, string sql)
    {
        var names = new List<string>(draft.Columns.Count);
        foreach (var column in draft.Columns)
        {
            // Explicit names are always simple, so any other name comes from the query itself.
            if (!SqlName.IsSimple(column.Name))
            {
                names.Clear();
                break;
            }

            names.Add(column.Name);
        }

        var labels = names.Count == 0 ? null : $" ({string.Join(", ", names)})";
        return $"CREATE VIEW {Qualified(draft.Item)}{labels} AS {sql}";
    }

    /// <summary>Writes a name with the schema it needs.</summary>
    /// <param name="item">Table or view.</param>
    /// <returns>The bare name.</returns>
    private static string Qualified(CatalogItem item) => item.Schema is null or MainSchema ? item.Name : $"{item.Schema}.{item.Name}";

    /// <summary>Writes the name that the engine stores for a table.</summary>
    /// <param name="schema">Schema, or null.</param>
    /// <param name="name">Table name.</param>
    /// <returns>The stored name.</returns>
    private static string Stored(string? schema, string name) => schema is null or MainSchema ? name : $"{schema}{StoredSeparator}{name}";

    /// <summary>Reports whether a condition only says that its column is required.</summary>
    /// <param name="row">Row of <c>reactivedb_constraints()</c>.</param>
    /// <param name="columns">Columns of the condition.</param>
    /// <returns>Whether the column definition already has the fact.</returns>
    private static bool IsRequired(IReadOnlyDictionary<string, object?> row, string[] columns) =>
        columns is [var column]
        && CatalogRow.Text(row, "expression") == $"{column} IS NOT NULL"
        && CatalogRow.Required(row, DraftRows.ConstraintField).EndsWith($"_{column}_not_null", StringComparison.Ordinal);

    /// <summary>Finds the table that a foreign key refers to. The catalog omits its schema, which the generated constraint name contains.</summary>
    /// <param name="table">Referencing table.</param>
    /// <param name="row">Row of <c>reactivedb_constraints()</c>.</param>
    /// <param name="columns">Referencing columns.</param>
    /// <param name="targets">Referenced columns.</param>
    /// <param name="parents">Tables referenced by each table.</param>
    /// <returns>The referenced table.</returns>
    private static CatalogItem Target(
        CatalogItem table,
        IReadOnlyDictionary<string, object?> row,
        string[] columns,
        string[] targets,
        Dictionary<(string? Schema, string Name), List<CatalogItem>> parents)
    {
        var name = CatalogRow.Required(row, "referenced_table");
        var constraint = CatalogRow.Text(row, DraftRows.ConstraintField);
        var found = new CatalogItem(CatalogKind.Table, name, table.Schema, null, table.Database);
        foreach (var parent in parents.GetValueOrDefault((table.Schema, table.Name)) ?? [])
        {
            if (!parent.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            found = parent;
            var generated = $"{Stored(table.Schema, table.Name)}_{string.Join('_', columns)}_{Stored(parent.Schema, parent.Name)}_{string.Join('_', targets)}_fkey";
            if (generated.Equals(constraint, StringComparison.OrdinalIgnoreCase))
            {
                break;
            }
        }

        return found;
    }

    /// <summary>Reads tables with their text and exact row counts.</summary>
    /// <param name="isComplete">Whether to add tables instead of completing a requested one.</param>
    /// <returns>Completion of the read.</returns>
    private async ValueTask ReadTablesAsync(bool isComplete)
    {
        var sql = $"SELECT schema_name, table_name, estimated_size, sql FROM reactivedb_tables() WHERE {Where(scope, DraftRows.TableField)}";
        await foreach (var row in query(sql, null, cancellationToken).ConfigureAwait(false))
        {
            var item = Relation(row, scope.Database);
            var draft = isComplete ? builder.Add(item) : builder.Find(item.Schema, item.Name);
            builder.Count();
            if (draft is null)
            {
                continue;
            }

            var text = Clean(CatalogRow.Text(row, SqlField));
            _texts.Add(draft, StoredTable.Parse(item.Kind is CatalogKind.Table ? text : null));
            draft.Definition = text;
            draft.Rows = item.Rows;
            draft.IsExactCount = item.Rows is not null;
            draft.ReadOnlyReason = isComplete ? CatalogEntries.ReadOnlyReason(item) : null;
        }
    }

    /// <summary>Reads columns, then completes the statements of views.</summary>
    /// <returns>Completion of the read.</returns>
    private async ValueTask ReadColumnsAsync()
    {
        var sql = $"""
            SELECT schema_name, table_name, column_name, column_default, is_nullable, data_type FROM reactivedb_columns()
            WHERE {Where(scope, DraftRows.TableField)} ORDER BY schema_name, table_name, column_index
            """;
        await foreach (var row in query(sql, null, cancellationToken).ConfigureAwait(false))
        {
            builder.Count();
            if (Find(row) is not { } draft)
            {
                continue;
            }

            var name = CatalogRow.Required(row, DraftRows.ColumnField);
            draft.Columns.Add(new(
                name,
                CatalogRow.Required(row, TypeField),
                draft.Item.Kind is CatalogKind.Table && !CatalogRow.Flag(row, "is_nullable"),
                Clean(CatalogRow.Text(row, "column_default")),
                false,
                null,
                name));
        }

        foreach (var draft in builder.Drafts)
        {
            if (draft is { Item.Kind: CatalogKind.View, Definition: { } text })
            {
                draft.Definition = View(draft, text);
            }
        }
    }

    /// <summary>Finds the types of the calculated columns of a requested view, which the catalog leaves out. Binding the query is enough, so no row is read.</summary>
    /// <returns>Completion of the read.</returns>
    private async ValueTask DescribeViewAsync()
    {
        if (scope.Name is null || builder.Drafts is not [{ Item.Kind: CatalogKind.View } draft] || !draft.Columns.Exists(static column => column.Type.Length == 0))
        {
            return;
        }

        try
        {
            var index = 0;
            await foreach (var row in query($"DESCRIBE SELECT * FROM {Qualified(draft.Item)}", null, cancellationToken).ConfigureAwait(false))
            {
                if (index < draft.Columns.Count)
                {
                    draft.Columns[index] = draft.Columns[index] with { Type = CatalogRow.Required(row, "column_type") };
                }

                index++;
            }
        }
        catch (Exception error) when (error is KeyNotFoundException or FormatException or InvalidOperationException or NotSupportedException)
        {
            draft.ReadOnlyReason = CatalogEntries.BrokenView;
        }
    }

    /// <summary>Reads keys, foreign keys and row conditions.</summary>
    /// <param name="parts">Facts to read.</param>
    /// <returns>Completion of the read.</returns>
    private async ValueTask ReadConstraintsAsync(ModelParts parts)
    {
        var parents = (parts & ModelParts.ForeignKeys) == 0 ? [] : await ParentsAsync().ConfigureAwait(false);
        var sql = $"""
            SELECT schema_name, table_name, constraint_type, constraint_name, expression, constraint_column_names, referenced_table, referenced_column_names
            FROM reactivedb_constraints() WHERE {Where(scope, DraftRows.TableField)} ORDER BY schema_name, table_name, constraint_index
            """;
        await foreach (var row in query(sql, null, cancellationToken).ConfigureAwait(false))
        {
            builder.Count();
            if (Find(row) is { } draft)
            {
                AddConstraint(draft, row, parts, parents);
            }
        }
    }

    /// <summary>Adds one constraint.</summary>
    /// <param name="draft">Table.</param>
    /// <param name="row">Row of <c>reactivedb_constraints()</c>.</param>
    /// <param name="parts">Facts to keep.</param>
    /// <param name="parents">Tables referenced by each table.</param>
    private void AddConstraint(
        TableDraft draft,
        IReadOnlyDictionary<string, object?> row,
        ModelParts parts,
        Dictionary<(string? Schema, string Name), List<CatalogItem>> parents)
    {
        var columns = CatalogRow.Names(row, ColumnsField);
        var type = CatalogRow.Text(row, "constraint_type");
        switch (type)
        {
            case "PRIMARY KEY" or "UNIQUE" when (parts & ModelParts.Keys) != 0:
            {
                var isPrimary = type is "PRIMARY KEY";
                draft.AddKey(new(_texts[draft].KeyName(isPrimary, columns), isPrimary, columns));
                break;
            }

            case "FOREIGN KEY" when (parts & ModelParts.ForeignKeys) != 0:
            {
                var targets = CatalogRow.Names(row, "referenced_column_names");
                draft.ForeignKeys.Add(new(null, columns, Target(draft.Item, row, columns, targets, parents), targets));
                break;
            }

            case "CHECK" when (parts & ModelParts.Checks) != 0 && !IsRequired(row, columns):
            {
                draft.Checks.Add(new(null, Clean(CatalogRow.Text(row, "expression")) ?? string.Empty));
                break;
            }

            default:
            {
                // Required columns are listed as conditions too, and other parts were not requested.
                break;
            }
        }
    }

    /// <summary>Reads the tables that each table refers to.</summary>
    /// <returns>Referenced tables by exact schema and name.</returns>
    private async ValueTask<Dictionary<(string? Schema, string Name), List<CatalogItem>>> ParentsAsync()
    {
        var parents = new Dictionary<(string? Schema, string Name), List<CatalogItem>>();
        var sql = $"""
            SELECT schema_name, object_name, referenced_schema_name, referenced_object_name FROM reactivedb_dependencies()
            WHERE dependency_type = 'FOREIGN KEY' AND {Where(scope, "object_name")}
            """;
        await foreach (var row in query(sql, null, cancellationToken).ConfigureAwait(false))
        {
            ref var targets = ref CollectionsMarshal.GetValueRefOrAddDefault(parents, (CatalogRow.Text(row, DraftRows.SchemaField), CatalogRow.Required(row, "object_name")), out _);
            targets ??= [];
            targets.Add(new(CatalogKind.Table, CatalogRow.Required(row, "referenced_object_name"), CatalogRow.Text(row, "referenced_schema_name"), null, scope.Database));
        }

        return parents;
    }

    /// <summary>Reads indexes that do not enforce keys, which are the only ones with names.</summary>
    /// <returns>Completion of the read.</returns>
    private async ValueTask ReadIndexesAsync()
    {
        var sql = $"""
            SELECT schema_name, table_name, index_name, is_unique, expressions, sql FROM reactivedb_indexes()
            WHERE index_name IS NOT NULL AND {Where(scope, DraftRows.TableField)} ORDER BY schema_name, table_name, index_name
            """;
        await foreach (var row in query(sql, null, cancellationToken).ConfigureAwait(false))
        {
            builder.Count();
            if (Find(row) is not { } draft)
            {
                continue;
            }

            var index = draft.Index(CatalogRow.Required(row, "index_name"), CatalogRow.Flag(row, "is_unique"), false);
            index.Definition = Clean(CatalogRow.Text(row, SqlField));

            // The engine keeps the letter case in which the condition was typed, but nothing else of it differs from the column.
            index.Filter = NativeIndex.Condition(draft.Columns, new IndexText(index.Definition).Filter);
            foreach (var part in CatalogRow.Required(row, "expressions").Split(", "))
            {
                index.Add(part, part, false);
            }
        }
    }

    /// <summary>Finds the table that a row belongs to.</summary>
    /// <param name="row">Catalog row.</param>
    /// <returns>The table, or null when it was not requested.</returns>
    private TableDraft? Find(IReadOnlyDictionary<string, object?> row) =>
        builder.Find(CatalogRow.Text(row, DraftRows.SchemaField), CatalogRow.Required(row, DraftRows.TableField)) is { } draft && _texts.ContainsKey(draft) ? draft : null;
}
