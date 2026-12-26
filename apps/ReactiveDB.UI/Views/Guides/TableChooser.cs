// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Guides;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Views.Guides;

/// <summary>Lists the tables of a source to choose one by its name.</summary>
internal static class TableChooser
{
    /// <summary>Creates the list.</summary>
    /// <param name="tables">Gets every table and view.</param>
    /// <param name="choose">Called with the chosen table.</param>
    /// <returns>The control.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static SearchList Create(Func<IReadOnlyList<TableModel>> tables, Action<TableModel> choose) => SearchList.Create(
        "Find a table",
        "Tables",
        static item => KeyOf(((TableModel)item).Item),
        static item => CreateRow((TableModel)item),
        pattern => Find(tables(), pattern),
        item => choose((TableModel)item));

    /// <summary>Gets what identifies a table when the tables are read again.</summary>
    /// <param name="item">Table or view.</param>
    /// <returns>Its complete name.</returns>
    private static object KeyOf(CatalogItem item) => (item.Database, item.Schema, item.Name);

    /// <summary>Creates the row of a table.</summary>
    /// <param name="table">Table or view.</param>
    /// <returns>The row.</returns>
    private static DockPanel CreateRow(TableModel table)
    {
        var row = new DockPanel { HorizontalSpacing = Build.Gap };
        row.Children.Add(Build.Docked(Build.Icon(table.Item.Kind is CatalogKind.View ? Icons.View : Icons.Table, Palette.Muted), Dock.Left));
        if (table.Rows is { } rows)
        {
            row.Children.Add(Build.Docked(Build.Label(StatusText.Rows(rows), Palette.Muted), Dock.Right));
        }

        row.Children.Add(Build.Label(GuideTables.Name(table.Item)));
        return row;
    }

    /// <summary>Finds the tables that match the search, best matches first.</summary>
    /// <param name="tables">Every table and view.</param>
    /// <param name="pattern">Searched text.</param>
    /// <returns>The tables.</returns>
    private static List<TableModel> Find(IReadOnlyList<TableModel> tables, string pattern)
    {
        var matches = new List<(int Score, int Position, TableModel Table)>();
        foreach (var table in tables)
        {
            // The schema can be typed too. The name alone counts more, so that "orders" finds that table before "big_orders".
            var score = pattern.Length == 0 ? 1 : Math.Max(FuzzyMatch.Score(pattern, table.Item.Name), FuzzyMatch.Score(pattern, GuideTables.Name(table.Item)));
            if (score > FuzzyMatch.None)
            {
                matches.Add((score, matches.Count, table));
            }
        }

        if (pattern.Length != 0)
        {
            matches.Sort(static (left, right) => left.Score == right.Score ? left.Position.CompareTo(right.Position) : right.Score.CompareTo(left.Score));
        }

        return matches.ConvertAll(static match => match.Table);
    }
}
