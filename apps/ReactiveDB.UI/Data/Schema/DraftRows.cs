// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Stores catalog rows with normalized column names in table drafts. Rows of tables that were not requested are ignored.</summary>
internal static class DraftRows
{
    /// <summary>Column holding a schema name.</summary>
    internal const string SchemaField = "schema_name";

    /// <summary>Column holding a table name.</summary>
    internal const string TableField = "table_name";

    /// <summary>Column holding a column name.</summary>
    internal const string ColumnField = "column_name";

    /// <summary>Column holding a kind of entry.</summary>
    internal const string TypeField = "type";

    /// <summary>Column holding a constraint name.</summary>
    internal const string ConstraintField = "constraint_name";

    /// <summary>Column holding a complete statement.</summary>
    internal const string DefinitionField = "definition";

    /// <summary>Column holding a part of a statement.</summary>
    private const string ClauseField = "clause";

    /// <summary>Column holding a statement that follows the definition.</summary>
    private const string TrailerField = "trailer";

    /// <summary>Column holding the line between statements that must be alone.</summary>
    private const string SeparatorField = "separator";

    /// <summary>Referential action that every source uses when none is given.</summary>
    private const string NoAction = "NO ACTION";

    /// <summary>Adds a table or view.</summary>
    /// <param name="builder">Destination.</param>
    /// <param name="database">Attached database, or null.</param>
    /// <param name="row">Catalog row.</param>
    internal static void AddTable(ModelBuilder builder, string? database, IReadOnlyDictionary<string, object?> row)
    {
        var item = CatalogEntries.Relation(CatalogRow.Required(row, TableField), CatalogRow.Text(row, SchemaField), database, CatalogRow.Required(row, TypeField));
        var rows = CatalogRow.Number(row, "estimated_rows");
        var draft = builder.Add(item with { Rows = rows });
        draft.Rows = rows;
        draft.Bytes = CatalogRow.Number(row, "bytes");
        draft.Comment = CatalogRow.Text(row, "comment");
        draft.Opening = CatalogRow.Text(row, "opening");
        draft.Closing = CatalogRow.Text(row, "closing");
        draft.Definition = CatalogRow.Text(row, DefinitionField);
        draft.Separator = CatalogRow.Text(row, SeparatorField);
        draft.ReadOnlyReason = CatalogRow.Text(row, "problem") ?? CatalogEntries.ReadOnlyReason(item);
        AddStatement(draft.Statements, CatalogRow.Text(row, TrailerField));
    }

    /// <summary>Stores the statement of a view.</summary>
    /// <param name="draft">View.</param>
    /// <param name="row">Catalog row.</param>
    internal static void AddDefinition(TableDraft draft, IReadOnlyDictionary<string, object?> row) => draft.Definition = CatalogRow.Text(row, DefinitionField);

    /// <summary>Adds a column.</summary>
    /// <param name="draft">Table or view.</param>
    /// <param name="row">Catalog row.</param>
    internal static void AddColumn(TableDraft draft, IReadOnlyDictionary<string, object?> row)
    {
        var name = CatalogRow.Required(row, ColumnField);

        // Some servers repeat the rules of the tables below a view, which do not apply to the view.
        var isView = draft.Item.Kind is CatalogKind.View;
        draft.Columns.Add(new(
            name,
            CatalogRow.Required(row, "data_type"),
            !isView && CatalogRow.Flag(row, "is_required"),
            isView ? null : CatalogRow.Text(row, "column_default"),
            CatalogRow.Flag(row, "is_identity"),
            SqlExpression.Unwrap(CatalogRow.Text(row, "computed")),
            name) { Comment = CatalogRow.Text(row, "comment"), Storage = CatalogRow.Text(row, "storage_type") });
        AddStatement(draft.Clauses, CatalogRow.Text(row, ClauseField));
        AddStatement(draft.Statements, CatalogRow.Text(row, TrailerField));
    }

    /// <summary>Adds one column of a key.</summary>
    /// <param name="draft">Table.</param>
    /// <param name="row">Catalog row.</param>
    internal static void AddKey(TableDraft draft, IReadOnlyDictionary<string, object?> row)
    {
        var isPrimary = CatalogRow.Flag(row, "is_primary");
        if (draft.AddKey(CatalogRow.Required(row, ConstraintField), isPrimary, CatalogRow.Required(row, ColumnField), CatalogRow.Text(row, "method")))
        {
            AddStatement(draft.Constraints, CatalogRow.Text(row, ClauseField));
        }
    }

    /// <summary>Adds one column pair of a foreign key.</summary>
    /// <param name="draft">Table.</param>
    /// <param name="row">Catalog row.</param>
    internal static void AddReference(TableDraft draft, IReadOnlyDictionary<string, object?> row)
    {
        var name = CatalogRow.Required(row, ConstraintField);
        var isNew = draft.AddReference(name, CatalogRow.Required(row, ColumnField), CatalogRow.Text(row, "ref_column"), (sources, targets) => new(
            name,
            sources,
            new(CatalogKind.Table, CatalogRow.Required(row, "ref_table"), CatalogRow.Text(row, "ref_schema"), null, draft.Item.Database),
            targets,
            Action(CatalogRow.Text(row, "on_delete")),
            Action(CatalogRow.Text(row, "on_update"))));
        if (isNew)
        {
            AddStatement(draft.Constraints, CatalogRow.Text(row, ClauseField));
        }
    }

    /// <summary>Stores the actions of a foreign key that a source lists separately.</summary>
    /// <param name="draft">Table.</param>
    /// <param name="row">Catalog row.</param>
    internal static void AddActions(TableDraft draft, IReadOnlyDictionary<string, object?> row)
    {
        var name = CatalogRow.Text(row, ConstraintField);
        var index = draft.ForeignKeys.FindIndex(key => key.Name == name);
        if (index < 0)
        {
            return;
        }

        draft.ForeignKeys[index] = draft.ForeignKeys[index] with
        {
            OnDelete = Action(CatalogRow.Text(row, "on_delete")),
            OnUpdate = Action(CatalogRow.Text(row, "on_update")),
        };
    }

    /// <summary>Adds a row condition.</summary>
    /// <param name="draft">Table.</param>
    /// <param name="row">Catalog row.</param>
    internal static void AddCheck(TableDraft draft, IReadOnlyDictionary<string, object?> row)
    {
        // MariaDB names the condition of a column after the column, which cannot be used to remove it.
        var name = CatalogRow.Text(row, "level") is "Column" ? null : CatalogRow.Text(row, ConstraintField);
        draft.Checks.Add(new(name, SqlExpression.Unwrap(CatalogRow.Text(row, "expression")) ?? string.Empty));
        AddStatement(draft.Constraints, CatalogRow.Text(row, ClauseField));
    }

    /// <summary>Adds one part of an index.</summary>
    /// <param name="draft">Table.</param>
    /// <param name="row">Catalog row.</param>
    internal static void AddIndex(TableDraft draft, IReadOnlyDictionary<string, object?> row)
    {
        var index = draft.Index(CatalogRow.Required(row, "index_name"), CatalogRow.Flag(row, "is_unique"), CatalogRow.Flag(row, "is_primary"));
        var part = CatalogRow.Required(row, "part");
        var term = CatalogRow.Text(row, "term") ?? part;
        if (CatalogRow.Flag(row, "is_included"))
        {
            index.Include(term);
            return;
        }

        index.Add(part, term, CatalogRow.Flag(row, "is_key"));
        index.Method = CatalogRow.Text(row, "method");
        index.Filter = SqlExpression.Unwrap(CatalogRow.Text(row, "filter"));
        index.Opening = CatalogRow.Text(row, "opening");
        index.Definition = CatalogRow.Text(row, DefinitionField);
    }

    /// <summary>Adds a trigger.</summary>
    /// <param name="draft">Table or view.</param>
    /// <param name="row">Catalog row.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static void AddTrigger(TableDraft draft, IReadOnlyDictionary<string, object?> row) =>
        draft.Triggers.Add(new(CatalogRow.Required(row, "trigger_name"), CatalogRow.Required(row, "detail"), CatalogRow.Text(row, DefinitionField)));

    /// <summary>Normalizes a referential action.</summary>
    /// <param name="action">Catalog text such as <c>SET_NULL</c>, or null.</param>
    /// <returns>SQL, or null for the default.</returns>
    internal static string? Action(string? action) => action?.Replace('_', ' ') is { } text && text != NoAction ? text : null;

    /// <summary>Adds text unless it is missing.</summary>
    /// <param name="target">Destination.</param>
    /// <param name="text">SQL, or null.</param>
    private static void AddStatement(List<string> target, string? text)
    {
        if (text is not null)
        {
            target.Add(text);
        }
    }
}
