// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Model;

/// <summary>Describes tables, columns, relations and other definitions for people.</summary>
/// <param name="contents">Definitions of the source.</param>
/// <param name="comments">Comments by schema, table and column.</param>
/// <param name="document">Receives the description.</param>
internal sealed class DataDictionary(ModelContents contents, IReadOnlyDictionary<(string Schema, string Table, string Column), string> comments, IDocument document)
{
    /// <summary>Level of a section.</summary>
    private const int Section = 2;

    /// <summary>Level of a part of a section.</summary>
    private const int Part = 3;

    /// <summary>Text for a rule that applies.</summary>
    private const string Yes = "Yes";

    /// <summary>Column title of names.</summary>
    private const string NameTitle = "Name";

    /// <summary>Column title of column lists.</summary>
    private const string ColumnsTitle = "Columns";

    /// <summary>Column title of comments.</summary>
    private const string CommentTitle = "Comment";

    /// <summary>Relations of the described tables, which come first, and of the others.</summary>
    private readonly ModelGraph _graph = ModelGraph.Create([.. contents.Tables, .. contents.Others]);

    /// <summary>Whether tables belong to several schemas, so that their names need one.</summary>
    private readonly bool _hasSchemas = HasSchemas([.. contents.Tables, .. contents.Others]);

    /// <summary>Writes the title and the list of tables.</summary>
    /// <param name="title">Title.</param>
    internal void WriteOverview(string title)
    {
        document.Heading(1, title);
        var time = TimeProvider.System.GetLocalNow().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        var relations = 0;
        foreach (var link in _graph.Links)
        {
            relations += IsDescribed(link.From) || IsDescribed(link.To) ? 1 : 0;
        }

        document.Paragraph($"{contents.Describe()} with {StatusText.Count(relations, "relation")}. Written {time}.");
        var rows = new List<DocumentCell[]>(contents.Tables.Count);
        var hasComments = false;
        for (var index = 0; index < contents.Tables.Count; index++)
        {
            var table = contents.Tables[index];
            hasComments |= !string.IsNullOrWhiteSpace(table.Comment);
            rows.Add(
            [
                new(NameOf(table.Item), AnchorOf(index)),
                new(KindOf(table.Item)),
                new(RowsOf(table), IsNumber: true),
                new(table.Columns.Count.ToString("N0", CultureInfo.CurrentCulture), IsNumber: true),
                new(table.Comment ?? string.Empty),
            ]);
        }

        Write([NameTitle, "Kind", "Rows", ColumnsTitle, CommentTitle], rows, hasComments);
    }

    /// <summary>Writes every table and view, and then sequences and functions.</summary>
    internal void WriteDetails()
    {
        for (var index = 0; index < contents.Tables.Count; index++)
        {
            WriteTable(index, contents.Tables[index]);
        }

        if (contents.Sequences.Count != 0)
        {
            document.Heading(Section, "Sequences");
            document.Table([NameTitle, "Start", "Step", "Last value"], SqlList.Map(contents.Sequences, static sequence => (DocumentCell[])
            [
                new(sequence.Item.Name),
                new(sequence.Start.ToString(CultureInfo.InvariantCulture), IsNumber: true),
                new(sequence.Increment.ToString(CultureInfo.InvariantCulture), IsNumber: true),
                new(sequence.Current?.ToString(CultureInfo.InvariantCulture) ?? string.Empty, IsNumber: true),
            ]));
        }

        if (contents.Routines.Count == 0)
        {
            return;
        }

        document.Heading(Section, "Functions and procedures");
        foreach (var routine in contents.Routines)
        {
            document.Heading(Part, routine.Item.Name);
            document.Code(routine.Definition ?? "The source hides this code.");
        }
    }

    /// <summary>Reports whether tables belong to several schemas.</summary>
    /// <param name="tables">Tables.</param>
    /// <returns>Whether they do.</returns>
    private static bool HasSchemas(IReadOnlyList<TableModel> tables)
    {
        foreach (var table in tables)
        {
            if (table.Item.Schema != tables[0].Item.Schema)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Names the kind of a relation.</summary>
    /// <param name="item">Relation.</param>
    /// <returns>Table or View.</returns>
    private static string KindOf(CatalogItem item) => item.Kind is CatalogKind.View ? "View" : "Table";

    /// <summary>Describes the number of rows.</summary>
    /// <param name="table">Table.</param>
    /// <returns>Number, or an empty string when it is unknown.</returns>
    private static string RowsOf(TableModel table)
    {
        if (table.Rows is not { } rows)
        {
            return string.Empty;
        }

        var text = rows.ToString("N0", CultureInfo.CurrentCulture);
        return table.IsExactCount ? text : $"about {text}";
    }

    /// <summary>Reports whether the document has a section about a table.</summary>
    /// <param name="table">Position of the table.</param>
    /// <returns>Whether it belongs to the scope.</returns>
    private bool IsDescribed(int table) => table >= 0 && table < contents.Tables.Count;

    /// <summary>Names the heading of a table.</summary>
    /// <param name="table">Position of the table, or -1.</param>
    /// <returns>A name without special characters, or null for a table without a section.</returns>
    private string? AnchorOf(int table) => IsDescribed(table) ? $"table-{(table + 1).ToString(CultureInfo.InvariantCulture)}" : null;

    /// <summary>Names a relation.</summary>
    /// <param name="item">Relation.</param>
    /// <returns>Name with its schema when there are several.</returns>
    private string NameOf(CatalogItem item) => _hasSchemas && item.Schema is { } schema ? $"{schema}.{item.Name}" : item.Name;

    /// <summary>Writes a table or view.</summary>
    /// <param name="index">Position of the table.</param>
    /// <param name="table">Table.</param>
    private void WriteTable(int index, TableModel table)
    {
        document.Heading(Section, NameOf(table.Item), AnchorOf(index));
        var rows = RowsOf(table);
        document.Paragraph(rows.Length == 0 ? KindOf(table.Item) : $"{KindOf(table.Item)} with {rows} {(table.Rows is 1 ? "row" : "rows")}");
        if (!string.IsNullOrWhiteSpace(table.Comment))
        {
            document.Paragraph(table.Comment);
        }

        WriteColumns(index, table);
        WriteRelations(index, table);
        WriteRules(table);
        if (table.Item.Kind is not CatalogKind.View || table.Definition is not { } definition)
        {
            return;
        }

        document.Heading(Part, "Query");
        document.Code(definition);
    }

    /// <summary>Writes the columns.</summary>
    /// <param name="index">Position of the table.</param>
    /// <param name="table">Table.</param>
    private void WriteColumns(int index, TableModel table)
    {
        var rows = new List<DocumentCell[]>(table.Columns.Count);
        var hasComments = false;
        foreach (var column in table.Columns)
        {
            var comment = comments.GetValueOrDefault((table.Item.Schema ?? string.Empty, table.Item.Name, column.Name), string.Empty);
            hasComments |= comment.Length != 0;
            var (key, target) = KeyOf(index, table, column.Name);
            var value = column.Computed is { } computed ? $"= {computed}" : column.Default ?? string.Empty;
            rows.Add(
            [
                new(column.Name),
                new(column.Type, IsCode: true),
                new(column.Required ? Yes : string.Empty),
                new(column.IsIdentity ? "next number" : value, IsCode: !column.IsIdentity),
                new(key, AnchorOf(target)),
                new(comment),
            ]);
        }

        Write(["Column", "Type", "Required", "Default", "Key", CommentTitle], rows, hasComments);
    }

    /// <summary>Describes the role of a column in keys and references.</summary>
    /// <param name="index">Position of the table.</param>
    /// <param name="table">Table.</param>
    /// <param name="column">Column name.</param>
    /// <returns>The role, and the referenced table or -1.</returns>
    private (string Text, int Target) KeyOf(int index, TableModel table, string column)
    {
        var text = new StringBuilder();
        foreach (var key in table.Keys)
        {
            if (NameList.Contains(key.Columns, column))
            {
                _ = text.Append(text.Length == 0 ? string.Empty : ", ").Append(key.IsPrimary ? "Primary key" : "Unique");
            }
        }

        foreach (var link in _graph.Links)
        {
            if (link.From != index || !NameList.Contains(link.Key.Columns, column))
            {
                continue;
            }

            _ = text.Append(text.Length == 0 ? "Refers to " : ", refers to ").Append(NameOf(_graph.Tables[link.To].Item));
            return (text.ToString(), link.To);
        }

        return (text.ToString(), -1);
    }

    /// <summary>Writes the relations in both directions.</summary>
    /// <param name="index">Position of the table.</param>
    /// <param name="table">Table.</param>
    private void WriteRelations(int index, TableModel table)
    {
        var rows = new List<DocumentCell[]>();
        foreach (var link in _graph.Links)
        {
            var key = link.Key;
            var actions = new StringBuilder();
            _ = key.OnDelete is null ? actions : actions.Append("On delete: ").Append(key.OnDelete.ToLowerInvariant()).Append(". ");
            _ = key.OnUpdate is null ? actions : actions.Append("On update: ").Append(key.OnUpdate.ToLowerInvariant()).Append('.');
            if (link.From == index)
            {
                var columns = $"{string.Join(", ", key.Columns)} to {string.Join(", ", key.TargetColumns)}";
                rows.Add([new("Refers to"), new(NameOf(_graph.Tables[link.To].Item), AnchorOf(link.To)), new(columns), new(actions.ToString().TrimEnd())]);
            }
            else if (link.To == index)
            {
                var columns = $"{string.Join(", ", key.TargetColumns)} from {string.Join(", ", key.Columns)}";
                rows.Add([new("Used by"), new(NameOf(_graph.Tables[link.From].Item), AnchorOf(link.From)), new(columns), new(actions.ToString().TrimEnd())]);
            }
        }

        if (rows.Count == 0)
        {
            return;
        }

        document.Heading(Part, $"Relations of {table.Item.Name}");
        document.Table(["Direction", "Table", ColumnsTitle, "Rule"], rows);
    }

    /// <summary>Writes conditions, indexes and triggers.</summary>
    /// <param name="table">Table.</param>
    private void WriteRules(TableModel table)
    {
        var rows = new List<DocumentCell[]>();
        foreach (var check in table.Checks)
        {
            rows.Add([new("Condition"), new(check.Name ?? string.Empty), new(check.Expression, IsCode: true)]);
        }

        foreach (var index in table.Indexes)
        {
            var filter = index.Filter is null ? string.Empty : $" where {index.Filter}";
            rows.Add([new(index.IsUnique ? "Unique index" : "Index"), new(index.Name), new($"{string.Join(", ", IndexOrder.Read(index))}{filter}", IsCode: true)]);
        }

        foreach (var trigger in table.Triggers)
        {
            rows.Add([new("Trigger"), new(trigger.Name), new(trigger.Detail)]);
        }

        if (rows.Count == 0)
        {
            return;
        }

        document.Heading(Part, $"Rules of {table.Item.Name}");
        document.Table(["Kind", NameTitle, "Definition"], rows);
    }

    /// <summary>Writes a table whose last column has comments, and leaves that column out when there are none.</summary>
    /// <param name="titles">Column titles.</param>
    /// <param name="rows">Rows.</param>
    /// <param name="hasComments">Whether a row has a comment.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void Write(string[] titles, List<DocumentCell[]> rows, bool hasComments) =>
        document.Table(hasComments ? titles : titles[..^1], hasComments ? rows : rows.ConvertAll(static row => row[..^1]));
}
