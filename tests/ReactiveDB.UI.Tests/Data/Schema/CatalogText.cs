// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data.Schema;

/// <summary>Writes explorer trees, definitions and dependencies as text, so that a test can compare them at once.</summary>
internal static class CatalogText
{
    /// <summary>Lists everything below an entry.</summary>
    /// <param name="catalog">Catalog.</param>
    /// <param name="parent">Entry, or null for the source.</param>
    /// <returns>One indented line for each entry.</returns>
    internal static async Task<string> TreeAsync(ISchemaCatalog catalog, CatalogItem? parent)
    {
        var text = new StringBuilder();
        await AddAsync(text, catalog, parent, string.Empty);
        return Lines(text);
    }

    /// <summary>Lists the entries directly below another.</summary>
    /// <param name="catalog">Catalog.</param>
    /// <param name="parent">Entry, or null for the source.</param>
    /// <returns>The entries.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task<CatalogItem[]> ChildrenAsync(ISchemaCatalog catalog, CatalogItem? parent) => catalog.BrowseAsync(parent, CancellationToken.None).ToArrayAsync().AsTask();

    /// <summary>Writes definitions.</summary>
    /// <param name="tables">Tables and views.</param>
    /// <returns>One line for each fact.</returns>
    internal static string Describe(params IReadOnlyList<TableModel> tables)
    {
        var text = new StringBuilder();
        foreach (var table in tables)
        {
            var rows = $"{Suffix(" rows ", table.Rows)}{(table.IsExactCount ? "!" : null)}";
            _ = text.AppendLine($"{table.Item.Kind} {Name(table.Item)}{Suffix(" is ", table.Item.Subtype)}{rows}{Suffix(" -- ", table.Comment)}");
            foreach (var column in table.Columns)
            {
                var flags = $"{(column.Required ? " required" : null)}{(column.IsIdentity ? " identity" : null)}";
                _ = text.AppendLine($"  {column.Name}: {column.Type}{flags}{Suffix(" default ", column.Default)}{Suffix(" computed ", column.Computed)}");
            }

            AddConstraints(text, table);
        }

        return Lines(text);
    }

    /// <summary>Writes entries.</summary>
    /// <param name="items">Entries.</param>
    /// <returns>One line for each entry.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Items(IReadOnlyList<CatalogItem> items) => Join(items, static item => $"{item.Kind} {Name(item)}{Suffix(" | ", item.Detail)}");

    /// <summary>Writes dependencies.</summary>
    /// <param name="dependents">Dependent entries.</param>
    /// <returns>One line for each entry.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Dependents(IReadOnlyList<DependentModel>? dependents) =>
        Join(dependents ?? [], static dependent => $"{dependent.Kind}: {dependent.Item.Kind} {Name(dependent.Item)}{Suffix(" | ", dependent.Detail)}");

    /// <summary>Writes one line for each entry of a list.</summary>
    /// <typeparam name="T">Entry type.</typeparam>
    /// <param name="items">Entries.</param>
    /// <param name="write">Writes one entry.</param>
    /// <returns>The lines.</returns>
    private static string Join<T>(IReadOnlyList<T> items, Func<T, string> write)
    {
        var text = new StringBuilder();
        foreach (var item in items)
        {
            _ = text.AppendLine(write(item));
        }

        return Lines(text);
    }

    /// <summary>Writes the keys, conditions, indexes and triggers of a table.</summary>
    /// <param name="text">Destination.</param>
    /// <param name="table">Definition.</param>
    private static void AddConstraints(StringBuilder text, TableModel table)
    {
        foreach (var key in table.Keys)
        {
            _ = text.AppendLine($"  {(key.IsPrimary ? "primary key" : "unique")} {key.Name}({string.Join(", ", key.Columns)})");
        }

        foreach (var key in table.ForeignKeys)
        {
            var actions = $"{Suffix(" on delete ", key.OnDelete)}{Suffix(" on update ", key.OnUpdate)}";
            _ = text.AppendLine($"  foreign key {key.Name}({string.Join(", ", key.Columns)}) to {Name(key.Target)}({string.Join(", ", key.TargetColumns)}){actions}");
        }

        foreach (var check in table.Checks)
        {
            _ = text.AppendLine($"  check {check.Name}({check.Expression})");
        }

        foreach (var index in table.Indexes)
        {
            _ = text.AppendLine($"  {(index.IsUnique ? "unique index" : "index")} {index.Name}({string.Join(" + ", index.Parts)}){Suffix(" using ", index.Method)}{Suffix(" where ", index.Filter)}");
        }

        foreach (var trigger in table.Triggers)
        {
            _ = text.AppendLine($"  trigger {trigger.Name} {trigger.Detail}");
        }
    }

    /// <summary>Adds the entries below another.</summary>
    /// <param name="text">Destination.</param>
    /// <param name="catalog">Catalog.</param>
    /// <param name="parent">Entry, or null for the source.</param>
    /// <param name="indent">Spaces before each line.</param>
    /// <returns>Completion of the read.</returns>
    private static async Task AddAsync(StringBuilder text, ISchemaCatalog catalog, CatalogItem? parent, string indent)
    {
        await foreach (var item in catalog.BrowseAsync(parent, CancellationToken.None))
        {
            var traits = item.Traits == ColumnTraits.None ? null : $" [{item.Traits}]";
            _ = text.AppendLine($"{indent}{item.Kind} {item.Name}{Suffix(" | ", item.Detail)}{traits}{Suffix(" rows ", item.Rows)}{(item.IsReadOnly ? " read only" : null)}");
            if (item.HasChildren)
            {
                await AddAsync(text, catalog, item, $"{indent}  ");
            }
        }
    }

    /// <summary>Writes the full name of an entry.</summary>
    /// <param name="item">Entry.</param>
    /// <returns>The database, schema, owner and name that are present, separated by dots.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Name(CatalogItem item) =>
        string.Join('.', Array.FindAll([item.Database, item.Schema, item.Owner, item.Name], static part => part is not null));

    /// <summary>Writes an optional fact.</summary>
    /// <param name="label">Text before it.</param>
    /// <param name="value">Fact, or null.</param>
    /// <returns>The labelled fact, or nothing.</returns>
    private static string? Suffix(string label, object? value) => value is null ? null : $"{label}{value}";

    /// <summary>Completes a text with the line ends of a C# literal.</summary>
    /// <param name="text">Written lines.</param>
    /// <returns>The lines without a final line end.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Lines(StringBuilder text) => text.ToString().ReplaceLineEndings("\n").TrimEnd('\n');
}
