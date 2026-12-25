// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using ReactiveDB.UI.Tests.Data.Editing;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Views;

/// <summary>Checks the order, visibility and text size of the columns of a grid.</summary>
public sealed class GridArrangementTests
{
    /// <summary>Position of the third column.</summary>
    private const int Third = 2;

    /// <summary>Position of the last column.</summary>
    private const int Last = 3;

    /// <summary>Text size that differs from the default.</summary>
    private const int LargeText = 20;

    /// <summary>A few rows.</summary>
    private static readonly object?[][] Rows = [[1, "Tea", "hot", 5], [2, "Milk", "cold", 6]];

    /// <summary>Columns appear in the chosen order without the hidden ones, frozen ones stay, and a changed text size keeps all of it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task KeepsArrangement()
    {
        using var rows = new MemoryRows(["id", "name", "state", "price"], Rows);
        await GridWindow.RunAsync(rows, static async window =>
        {
            var grid = window.Grid;
            grid.ArrangeColumns([Last, 1, 0, Third], new HashSet<int> { 1 }, 0);
            GridWindow.Draw();
            var columns = grid.Columns;
            await Assert.That(columns.Count).IsEqualTo(Last);
            await Assert.That($"{columns.Model(0)} {columns.Model(1)} {columns.Model(Third)}").IsEqualTo("3 0 2");
            await Assert.That(columns.Frozen).IsEqualTo(1 + 1);
            await Assert.That(columns.LastFrozen).IsEqualTo(0);
            grid.Select(1, 0);
            await Assert.That(grid.Range.Left).IsEqualTo(1);
            await Assert.That(grid.Current).IsEqualTo((1, 0));
            await Assert.That(grid.CellAt(window.Cell(1, Third))).IsEqualTo((1, Third));
            await Assert.That(grid.CellAt(window.Header(0))).IsNull();
            await Assert.That(grid.CellAt(new(window.Window.Width, 0))).IsNull();
            var height = grid.RowHeight;
            ((App)Application.Current!).Settings!.Update(static settings => settings with { GridTextSize = LargeText });
            GridWindow.Draw();
            await Assert.That(grid.RowHeight).IsGreaterThan(height);
            await Assert.That(string.Join(' ', columns.Order)).IsEqualTo("3 1 0 2");
            await Assert.That(columns.Count).IsEqualTo(Last);
            await Assert.That(columns.Frozen).IsEqualTo(1 + 1);
            grid.ShowColumns();
            await Assert.That(columns.Count).IsEqualTo(Last + 1);
        });
    }
}
