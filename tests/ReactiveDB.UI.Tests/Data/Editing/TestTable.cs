// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data.Editing;

/// <summary>Creates table models from compact text.</summary>
internal static class TestTable
{
    /// <summary>Creates a model.</summary>
    /// <param name="name">Table name.</param>
    /// <param name="columns">Columns separated by semicolons, each a name, a type and an optional exclamation mark for a required column.</param>
    /// <param name="key">Key columns separated by commas, or empty.</param>
    /// <param name="schema">Schema, or null.</param>
    /// <returns>The model.</returns>
    internal static TableModel Create(string name, string columns, string key, string? schema = null) => new(
        new(CatalogKind.Table, name, schema),
        Array.ConvertAll(columns.Split(';'), static text => Column(text.Trim())),
        key.Length == 0 ? [] : [new(null, true, key.Split(','))],
        [],
        [],
        []);

    /// <summary>Creates a query for a whole table.</summary>
    /// <param name="table">Table.</param>
    /// <param name="sort">Sort columns separated by commas, with a minus sign for a descending order.</param>
    /// <returns>The query.</returns>
    internal static TableQuery Query(TableModel table, string sort = "") => new(
        table,
        [],
        sort.Length == 0 ? [] : Array.ConvertAll(sort.Split(','), static name => new SortColumn(name.TrimStart('-'), name.StartsWith('-'))),
        null);

    /// <summary>Creates a column.</summary>
    /// <param name="text">Name, type and optional exclamation mark.</param>
    /// <returns>The column.</returns>
    private static ColumnModel Column(string text)
    {
        var space = text.IndexOf(' ', StringComparison.Ordinal);
        return new(text[..space], text[(space + 1)..].TrimEnd('!'), text.EndsWith('!'));
    }
}
