// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.State.Code;

/// <summary>Explains a table or column that a statement names.</summary>
/// <param name="Title">Name with its type.</param>
/// <param name="Text">Explanation.</param>
internal sealed record CodeMeaning(string Title, string Text)
{
    /// <summary>Most columns that are listed.</summary>
    private const int ListedColumns = 12;

    /// <summary>Explains a token.</summary>
    /// <param name="excerpt">Statement.</param>
    /// <param name="index">Token.</param>
    /// <param name="catalog">Names of the source.</param>
    /// <param name="schema">Schema that is searched first, or null.</param>
    /// <returns>The explanation, or null.</returns>
    internal static CodeMeaning? Find(CodeExcerpt excerpt, int index, CodeCatalog catalog, string? schema)
    {
        var (tokens, text) = (excerpt.Tokens, excerpt.Text);
        if (!CodeNames.IsName(tokens[index]))
        {
            return null;
        }

        var name = CodeNames.Unquote(tokens[index].In(text));
        var owner = index > 1 && tokens[index - 1].Is(text, ".") ? CodeNames.Unquote(tokens[index - 1 - 1].In(text)) : null;
        var sources = CodeSources.Read(excerpt, catalog, schema).FindAll(source => source.IsVisible(excerpt.Offset));
        if (sources.Find(source => source.Table is not null && (IsEqual(source.Name, name) || IsEqual(source.Table.Item.Name, name))) is { Table: { } table })
        {
            return Describe(table);
        }

        foreach (var source in sources)
        {
            if ((owner is null || IsEqual(owner, source.Name)) && Column(source, name) is { } column)
            {
                return Describe(source, column);
            }
        }

        return null;
    }

    /// <summary>Compares two names without regard to case.</summary>
    /// <param name="left">First name.</param>
    /// <param name="right">Second name.</param>
    /// <returns>Whether they are equal.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool IsEqual(string left, string right) => left.Equals(right, StringComparison.OrdinalIgnoreCase);

    /// <summary>Finds a column.</summary>
    /// <param name="source">Source.</param>
    /// <param name="name">Name of the column.</param>
    /// <returns>The column, or null.</returns>
    private static ColumnModel? Column(CodeSource source, string name)
    {
        foreach (var column in source.Columns)
        {
            if (IsEqual(column.Name, name))
            {
                return column;
            }
        }

        return null;
    }

    /// <summary>Describes a table.</summary>
    /// <param name="table">Table.</param>
    /// <returns>The explanation.</returns>
    private static CodeMeaning Describe(TableModel table)
    {
        var columns = new List<string>();
        foreach (var column in table.Columns)
        {
            columns.Add($"{column.Name} {column.Type}".TrimEnd());
        }

        var more = columns.Count > ListedColumns ? $" and {columns.Count - ListedColumns:N0} more" : string.Empty;
        var kind = table.Item.Kind is CatalogKind.View ? "View" : "Table";
        var rows = table.Rows is { } count ? $", {(table.IsExactCount ? string.Empty : "about ")}{StatusText.Rows(count)}" : string.Empty;
        return new($"{kind} {table.Item.Name}{rows}", $"{string.Join(", ", columns.GetRange(0, Math.Min(columns.Count, ListedColumns)))}{more}");
    }

    /// <summary>Describes a column.</summary>
    /// <param name="source">Source.</param>
    /// <param name="column">Column.</param>
    /// <returns>The explanation.</returns>
    private static CodeMeaning Describe(CodeSource source, ColumnModel column)
    {
        var facts = new List<string> { $"Column of {source.Table?.Item.Name ?? source.Name}" };
        if (column.Required)
        {
            facts.Add("required");
        }

        if (source.Table is { } table)
        {
            AddKeys(facts, table, column.Name);
        }

        return new($"{column.Name} {column.Type}".TrimEnd(), string.Join(", ", facts));
    }

    /// <summary>Adds what the keys of a table say about a column.</summary>
    /// <param name="facts">Destination.</param>
    /// <param name="table">Table.</param>
    /// <param name="column">Name of the column.</param>
    private static void AddKeys(List<string> facts, TableModel table, string column)
    {
        foreach (var key in table.Keys)
        {
            if (Contains(key.Columns, column))
            {
                facts.Add(key.IsPrimary ? "primary key" : "unique");
            }
        }

        foreach (var key in table.ForeignKeys)
        {
            if (Contains(key.Columns, column))
            {
                facts.Add($"refers to {key.Target.Name}");
            }
        }
    }

    /// <summary>Reports whether a key uses a column.</summary>
    /// <param name="columns">Columns of the key.</param>
    /// <param name="name">Name of the column.</param>
    /// <returns>Whether it is one of them.</returns>
    private static bool Contains(IReadOnlyList<string> columns, string name)
    {
        foreach (var column in columns)
        {
            if (column == name)
            {
                return true;
            }
        }

        return false;
    }
}
