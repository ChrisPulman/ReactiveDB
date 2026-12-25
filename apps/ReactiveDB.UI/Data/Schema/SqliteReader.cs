// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data.Common;

namespace ReactiveDB.UI.Data.Schema;

/// <summary>Reads table definitions of one SQLite database. The pragma functions omit names, conditions and expressions, which come from the stored text.</summary>
/// <param name="query">Runs a query on a connection that holds the attachments.</param>
/// <param name="scope">Database or table.</param>
/// <param name="builder">Receives the facts.</param>
/// <param name="cancellationToken">Stops the read.</param>
internal sealed class SqliteReader(CatalogQuery query, CatalogScope scope, ModelBuilder builder, CancellationToken cancellationToken)
{
    /// <summary>Tables and views that the user created.</summary>
    internal const string Visible = @"l.type IN ('table', 'view', 'virtual') AND l.name NOT LIKE 'sqlite\_%' ESCAPE '\'";

    /// <summary>Kind of a table or view.</summary>
    internal const string Type = "CASE l.type WHEN 'view' THEN 'VIEW' WHEN 'virtual' THEN 'VIRTUAL TABLE' ELSE 'TABLE' END AS type";

    /// <summary>Column holding a declared type.</summary>
    internal const string TypeField = "data_type";

    /// <summary>Facts about a column. Hidden columns of virtual tables are omitted.</summary>
    private const string ColumnFacts = """
        c.name AS column_name, c.type AS data_type, c."notnull" AS is_required, c.dflt_value AS column_default, c.pk AS key_position, c.hidden AS visibility
        """;

    /// <summary>Column type that makes a primary key the row number.</summary>
    private const string RowNumberType = "INTEGER";

    /// <summary>Text of each table that was found.</summary>
    private readonly Dictionary<string, StoredTable> _texts = [];

    /// <summary>Primary key columns of the current table by position.</summary>
    private readonly SortedDictionary<long, string> _keys = [];

    /// <summary>Source of the queries: one table, or all of them.</summary>
    private readonly string _from = scope.Name is null ? "pragma_table_list AS l" : $"pragma_table_list({SqliteCatalog.NameMarker}) AS l";

    /// <summary>Condition that goes with the source.</summary>
    private readonly string _where = $"l.schema = {SqliteCatalog.DatabaseMarker} AND {Visible}{(scope.Tables.Count == 0 ? null : $" AND {scope.Choice(null, "l.name")}")}";

    /// <summary>Reads tables and views.</summary>
    /// <param name="parts">Facts to read.</param>
    /// <returns>Completion of the read.</returns>
    internal async ValueTask ReadAsync(ModelParts parts)
    {
        await ReadTablesAsync((parts & ModelParts.Tables) != 0, (parts & ModelParts.Checks) != 0).ConfigureAwait(false);
        await ReadColumnsAsync().ConfigureAwait(false);
        if ((parts & ModelParts.ForeignKeys) != 0)
        {
            await ReadReferencesAsync().ConfigureAwait(false);
        }

        if ((parts & (ModelParts.Keys | ModelParts.Indexes)) != 0)
        {
            await ReadIndexesAsync().ConfigureAwait(false);
        }

        if ((parts & ModelParts.Triggers) != 0)
        {
            await ReadTriggersAsync().ConfigureAwait(false);
        }
    }

    /// <summary>Reads tables with their text and row conditions.</summary>
    /// <param name="isComplete">Whether to add tables instead of completing a requested one.</param>
    /// <param name="hasChecks">Whether to add row conditions.</param>
    /// <returns>Completion of the read.</returns>
    private async ValueTask ReadTablesAsync(bool isComplete, bool hasChecks)
    {
        var sql = $"""
            SELECT l.name AS table_name, {Type}, m.sql AS definition
            FROM {_from} LEFT JOIN {SqliteCatalog.Master(scope.Database)} AS m ON m.name = l.name AND m.type IN ('table', 'view') WHERE {_where}
            """;
        await foreach (var row in RowsAsync(sql, scope).ConfigureAwait(false))
        {
            var item = SqliteCatalog.Relation(row, scope.Database);
            var draft = isComplete ? builder.Add(item) : builder.Find(null, item.Name);
            if (draft is null)
            {
                continue;
            }

            var definition = CatalogRow.Text(row, DraftRows.DefinitionField);
            var text = StoredTable.Parse(item is { Kind: CatalogKind.Table, Subtype: null } ? definition : null);
            _texts[item.Name] = text;
            draft.Definition = definition;
            draft.ReadOnlyReason = isComplete ? CatalogEntries.ReadOnlyReason(item) : null;
            if (hasChecks)
            {
                draft.Checks.AddRange(text.Checks);
            }
        }
    }

    /// <summary>Reads the columns of every table, one table at a time when a broken view stops the common query.</summary>
    /// <returns>Completion of the read.</returns>
    private async ValueTask ReadColumnsAsync()
    {
        var sql = $"""
            SELECT l.name AS table_name, {ColumnFacts} FROM {_from} JOIN pragma_table_xinfo(l.name, l.schema) AS c WHERE {_where} AND c.hidden <> 1 ORDER BY l.name, c.cid
            """;
        try
        {
            await ReadColumnsAsync(sql, scope).ConfigureAwait(false);
        }
        catch (DbException) when (builder.Drafts.Count != 0)
        {
            foreach (var draft in builder.Drafts)
            {
                await ReadColumnsAsync(draft).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Reads the columns of one table and keeps the reason when it cannot be read.</summary>
    /// <param name="draft">Table or view.</param>
    /// <returns>Completion of the read.</returns>
    private async ValueTask ReadColumnsAsync(TableDraft draft)
    {
        const string sql = $"""
            SELECT {SqliteCatalog.NameMarker} AS table_name, {ColumnFacts} FROM pragma_table_xinfo({SqliteCatalog.NameMarker}, {SqliteCatalog.DatabaseMarker}) AS c
            WHERE c.hidden <> 1 ORDER BY c.cid
            """;
        draft.Columns.Clear();
        draft.Keys.Clear();
        _keys.Clear();
        try
        {
            await ReadColumnsAsync(sql, scope with { Name = draft.Item.Name }).ConfigureAwait(false);
        }
        catch (DbException error)
        {
            draft.ReadOnlyReason = draft.Item.Kind is CatalogKind.View ? CatalogEntries.BrokenView : $"This table cannot be read. {error.Message}";
        }
    }

    /// <summary>Runs one query for columns and adds the primary keys.</summary>
    /// <param name="sql">Query ordered by table and position.</param>
    /// <param name="tables">Database or table.</param>
    /// <returns>Completion of the read.</returns>
    private async ValueTask ReadColumnsAsync(string sql, CatalogScope tables)
    {
        TableDraft? current = null;
        await foreach (var row in RowsAsync(sql, tables).ConfigureAwait(false))
        {
            if (Find(row) is not { } draft)
            {
                continue;
            }

            if (draft != current)
            {
                AddPrimaryKey(current);
                current = draft;
            }

            AddColumn(draft, row);
        }

        AddPrimaryKey(current);
    }

    /// <summary>Adds a column and remembers its place in the primary key.</summary>
    /// <param name="draft">Table or view.</param>
    /// <param name="row">Catalog row.</param>
    private void AddColumn(TableDraft draft, IReadOnlyDictionary<string, object?> row)
    {
        var name = CatalogRow.Required(row, DraftRows.ColumnField);
        if (CatalogRow.Number(row, "key_position") is { } position and not 0)
        {
            _keys.Add(position, name);
        }

        draft.Columns.Add(new(
            name,
            CatalogRow.Required(row, TypeField),
            CatalogRow.Flag(row, "is_required"),
            CatalogRow.Text(row, "column_default"),
            false,
            CatalogRow.Flag(row, "visibility") ? _texts[draft.Item.Name].Computed.GetValueOrDefault(name) : null,
            name));
    }

    /// <summary>Adds the primary key that was collected. A key of one INTEGER column receives row numbers.</summary>
    /// <param name="draft">Table, or null before the first one.</param>
    private void AddPrimaryKey(TableDraft? draft)
    {
        if (draft is null || _keys.Count == 0)
        {
            return;
        }

        string[] columns = [.. _keys.Values];
        _keys.Clear();
        var text = _texts[draft.Item.Name];
        draft.AddKey(new(text.KeyName(true, columns), true, columns));
        var index = draft.Columns.FindIndex(column => column.Name == columns[0]);
        if (columns.Length == 1 && !text.HasNoRowNumber && draft.Columns[index].Type.Equals(RowNumberType, StringComparison.OrdinalIgnoreCase))
        {
            draft.Columns[index] = draft.Columns[index] with { IsIdentity = true };
        }
    }

    /// <summary>Reads foreign keys. A reference without columns points to the primary key of its table.</summary>
    /// <returns>Completion of the read.</returns>
    private async ValueTask ReadReferencesAsync()
    {
        var sql = $"""
            SELECT l.name AS table_name, f.id, f."from" AS column_name, f."table" AS ref_table, f.on_update, f.on_delete,
              COALESCE(f."to", (SELECT p.name FROM pragma_table_xinfo(f."table", l.schema) AS p WHERE p.pk = f.seq + 1)) AS ref_column
            FROM {_from} JOIN pragma_foreign_key_list(l.name, l.schema) AS f WHERE {_where} AND l.type = 'table' ORDER BY l.name, f.id DESC, f.seq
            """;
        await foreach (var row in RowsAsync(sql, scope).ConfigureAwait(false))
        {
            _ = Find(row)?.AddReference(CatalogRow.Required(row, "id"), CatalogRow.Required(row, DraftRows.ColumnField), CatalogRow.Text(row, "ref_column"), (sources, targets) => new(
                null,
                sources,
                new(CatalogKind.Table, CatalogRow.Required(row, "ref_table"), null, null, scope.Database),
                targets,
                DraftRows.Action(CatalogRow.Text(row, "on_delete")),
                DraftRows.Action(CatalogRow.Text(row, "on_update"))));
        }

        foreach (var draft in builder.Drafts)
        {
            for (var index = 0; index < draft.ForeignKeys.Count; index++)
            {
                var key = draft.ForeignKeys[index];
                draft.ForeignKeys[index] = key with { Name = _texts[draft.Item.Name].ReferenceName(key.Columns) };
            }
        }
    }

    /// <summary>Reads indexes and the unique constraints that SQLite enforces with automatic indexes.</summary>
    /// <returns>Completion of the read.</returns>
    private async ValueTask ReadIndexesAsync()
    {
        var sql = $"""
            SELECT l.name AS table_name, i.name AS index_name, i."unique" AS is_unique, i.origin, x.name AS part, x.seqno AS position, m.sql AS definition
            FROM {_from} JOIN pragma_index_list(l.name, l.schema) AS i JOIN pragma_index_xinfo(i.name, l.schema) AS x
              LEFT JOIN {SqliteCatalog.Master(scope.Database)} AS m ON m.type = 'index' AND m.name = i.name
            WHERE {_where} AND l.type = 'table' AND i.origin <> 'pk' AND x.key = 1 ORDER BY l.name, i.seq DESC, x.seqno
            """;
        var text = new IndexText(null);
        await foreach (var row in RowsAsync(sql, scope).ConfigureAwait(false))
        {
            if (Find(row) is not { } draft)
            {
                continue;
            }

            var name = CatalogRow.Required(row, "index_name");
            if (CatalogRow.Text(row, "origin") is "u")
            {
                _ = draft.AddKey(name, false, CatalogRow.Required(row, "part"));
                continue;
            }

            var definition = CatalogRow.Text(row, DraftRows.DefinitionField);
            text = text.Sql == definition ? text : new(definition);
            var index = draft.Index(name, CatalogRow.Flag(row, "is_unique"), false);
            index.Definition = definition;
            index.Filter = text.Filter;
            var part = CatalogRow.Text(row, "part") ?? text.Part((int)(CatalogRow.Number(row, "position") ?? 0));
            index.Add(part, part, false);
        }

        NameKeys();
    }

    /// <summary>Replaces the names of automatic indexes with the names given by the user.</summary>
    private void NameKeys()
    {
        foreach (var draft in builder.Drafts)
        {
            for (var index = 0; index < draft.Keys.Count; index++)
            {
                var key = draft.Keys[index];
                draft.Keys[index] = key with { Name = _texts[draft.Item.Name].KeyName(key.IsPrimary, key.Columns) };
            }
        }
    }

    /// <summary>Reads triggers.</summary>
    /// <returns>Completion of the read.</returns>
    private async ValueTask ReadTriggersAsync()
    {
        var table = scope.Name is null ? null : $" AND m.tbl_name = {SqliteCatalog.NameMarker} COLLATE NOCASE";
        var sql = $"""
            SELECT m.tbl_name AS table_name, m.name AS trigger_name, m.sql AS definition FROM {SqliteCatalog.Master(scope.Database)} AS m WHERE m.type = 'trigger'{table}
            ORDER BY m.tbl_name, m.name
            """;
        await foreach (var row in RowsAsync(sql, scope).ConfigureAwait(false))
        {
            var definition = CatalogRow.Text(row, DraftRows.DefinitionField);
            Find(row)?.Triggers.Add(new(CatalogRow.Required(row, "trigger_name"), TriggerText.Event(definition), definition));
        }
    }

    /// <summary>Finds the table that a row belongs to.</summary>
    /// <param name="row">Catalog row.</param>
    /// <returns>The table, or null when it was not requested.</returns>
    private TableDraft? Find(IReadOnlyDictionary<string, object?> row)
    {
        var name = CatalogRow.Required(row, DraftRows.TableField);
        return _texts.ContainsKey(name) ? builder.Find(null, name) : null;
    }

    /// <summary>Runs a query and counts its rows.</summary>
    /// <param name="sql">Query.</param>
    /// <param name="tables">Database or table.</param>
    /// <returns>Catalog rows.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private IAsyncEnumerable<IReadOnlyDictionary<string, object?>> RowsAsync(string sql, CatalogScope tables) =>
        query(sql, SqliteCatalog.Parameters(tables), cancellationToken).Select(row =>
        {
            builder.Count();
            return row;
        });
}
