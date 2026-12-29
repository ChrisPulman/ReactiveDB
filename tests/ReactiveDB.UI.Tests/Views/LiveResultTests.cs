// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Views;

/// <summary>Checks that the user can go on in a result while its query is repeated after changes.</summary>
public sealed class LiveResultTests
{
    /// <summary>Query that is repeated.</summary>
    private const string Read = "SELECT id, city FROM offices";

    /// <summary>Column names of the prepared rows.</summary>
    private const string Columns = "id,city";

    /// <summary>First rows.</summary>
    private const string Before = "1|Oslo;2|Bergen;3|Tromso";

    /// <summary>The same rows below a new one.</summary>
    private const string Added = "0|Alta;1|Oslo;2|Bergen;3|Tromso";

    /// <summary>City of the row that the user selects.</summary>
    private const string Chosen = "Bergen";

    /// <summary>Title of another view.</summary>
    private const string Other = "Other";

    /// <summary>Lists changes of the rows.</summary>
    /// <returns>Rows after the change, the city in the selected row, or null when it is gone, and whether the rows are sorted by city.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static IEnumerable<(string Rows, string? City, bool IsSorted)> Changes() =>
    [
        (Added, Chosen, false),
        ("2|Bergen;3|Tromso;1|Oslo", Chosen, false),
        ("0|Alta;1|Oslo;2|Stavanger;3|Tromso", "Stavanger", false),
        ("1|Oslo;3|Tromso;4|Molde", null, false),
        ("0|Vardo;1|Oslo;2|Bergen;3|Tromso", Chosen, true),
        ("1|Oslo;3|Tromso;4|Molde", null, true),
    ];

    /// <summary>Lists changes after which another row has the first value of the selected one.</summary>
    /// <returns>Query, rows before and rows after the change.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static IEnumerable<(string Sql, string Before, string After)> OtherRows() =>
    [
        ("SELECT amount, city FROM offices", "5|Oslo;4|Bergen", "4|Oslo;5|Bergen"),
        ("SELECT count(*), city FROM offices GROUP BY city", "5|Oslo;4|Bergen", "5|Bergen"),
        (Read, "1|Oslo;2|Bergen", "2|Bergen;1|Hamar;1|Alta"),
    ];

    /// <summary>The same row stays selected when its place changes, and nothing is selected when it is gone, so that nobody copies another one.</summary>
    /// <param name="after">Rows after the change.</param>
    /// <param name="city">City in the selected row, or null when it is gone.</param>
    /// <param name="isSorted">Whether the user has sorted the rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(nameof(Changes))]
    public async Task SelectionFollowsItsRow(string after, string? city, bool isSorted)
    {
        var rows = Before;
        await EditorWindow.RunAsync(sql => [new(sql, SessionReader.Rows(Columns, rows), 0)], async window =>
        {
            await window.ExecuteAsync(Read);
            var grid = window.Editor.Results.Grid;
            if (isSorted)
            {
                await window.Editor.Results.SortAsync(1, true);
            }

            await Assert.That(grid.Focus()).IsTrue();
            Interface.Press(grid, PhysicalKey.Home, RawInputModifiers.Control);
            while (City(grid) != Chosen)
            {
                Interface.Press(grid, PhysicalKey.ArrowDown);
            }

            rows = after;
            await RepeatAsync(window);
            await Assert.That(City(grid)).IsEqualTo(city);
            await Assert.That(grid.IsReleased).IsEqualTo(city is null);
            await Assert.That(grid.IsFocused).IsTrue();
        });
    }

    /// <summary>Nothing is selected when it is not certain which row the selected one is now. Its first value alone can belong to another row.</summary>
    /// <param name="sql">Query.</param>
    /// <param name="before">First rows.</param>
    /// <param name="after">Rows after the change.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(nameof(OtherRows))]
    public async Task SelectionNeverMovesToAnotherRow(string sql, string before, string after)
    {
        var rows = before;
        await EditorWindow.RunAsync(text => [new(text, SessionReader.Rows(Columns, rows), 0)], async window =>
        {
            await window.ExecuteAsync(sql);
            var grid = window.Editor.Results.Grid;
            Interface.Click(grid);
            Interface.Press(grid, PhysicalKey.ArrowDown);
            Interface.Press(grid, PhysicalKey.Home, RawInputModifiers.Control);
            await Assert.That(City(grid)).IsEqualTo("Oslo");
            rows = after;
            await RepeatAsync(window);
            await Assert.That(City(grid)).IsNull();
        });
    }

    /// <summary>A row that takes the place of one between the selected ones is not selected with them.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReplacedRowIsNotSelected()
    {
        var rows = Added;
        await EditorWindow.RunAsync(sql => [new(sql, SessionReader.Rows(Columns, rows), 0)], async window =>
        {
            await window.ExecuteAsync(Read);
            var grid = window.Editor.Results.Grid;
            Interface.Focus(grid);
            Interface.Press(grid, PhysicalKey.ArrowDown, RawInputModifiers.Shift);
            Interface.Press(grid, PhysicalKey.ArrowDown, RawInputModifiers.Shift);
            await Assert.That((grid.Range.Top, grid.Range.Bottom)).IsEqualTo((0, 1 + 1));

            // A changed row between them is still the same one.
            rows = "0|Alta;1|Hamar;2|Bergen;3|Tromso";
            await RepeatAsync(window);
            await Assert.That((grid.Range.Top, grid.Range.Bottom)).IsEqualTo((0, 1 + 1));
            rows = "0|Alta;5|Molde;2|Bergen;3|Tromso";
            await RepeatAsync(window);
            await Assert.That((grid.Range.Top, grid.Range.Bottom)).IsEqualTo((1 + 1, 1 + 1));
            await Assert.That(City(grid)).IsEqualTo(Chosen);
        });
    }

    /// <summary>The first row stays selected, whichever it is, as long as the user has chosen none.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnusedSelectionStaysAtTheTop()
    {
        var rows = Before;
        await EditorWindow.RunAsync(sql => [new(sql, SessionReader.Rows(Columns, rows), 0)], async window =>
        {
            await window.ExecuteAsync(Read);
            rows = Added;
            await RepeatAsync(window);
            await Assert.That(City(window.Editor.Results.Grid)).IsEqualTo("Alta");
            Interface.Focus(window.Editor.Results.Grid);

            // Whoever goes away from this row and back has chosen it.
            Interface.Press(window.Editor.Results.Grid, PhysicalKey.ArrowDown);
            Interface.Press(window.Editor.Results.Grid, PhysicalKey.ArrowUp);
            rows = $"5|Hamar;{Added}";
            await RepeatAsync(window);
            await Assert.That(City(window.Editor.Results.Grid)).IsEqualTo("Alta");
        });
    }

    /// <summary>Several selected rows stay selected together. A row that comes between them is not selected with them, except when all rows are selected.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SeveralRowsStaySelected()
    {
        var rows = Before;
        await EditorWindow.RunAsync(sql => [new(sql, SessionReader.Rows(Columns, rows), 0)], async window =>
        {
            await window.ExecuteAsync(Read);
            var grid = window.Editor.Results.Grid;
            Interface.Focus(grid);
            Interface.Press(grid, PhysicalKey.ArrowDown);
            Interface.Press(grid, PhysicalKey.ArrowDown, RawInputModifiers.Shift);
            await Assert.That((grid.Range.Top, grid.Range.Bottom)).IsEqualTo((1, 1 + 1));
            rows = Added;
            await RepeatAsync(window);
            await Assert.That((grid.Range.Top, grid.Range.Bottom)).IsEqualTo((1 + 1, 1 + 1 + 1));
            rows = "0|Alta;1|Oslo;2|Bergen;5|Hamar;3|Tromso";
            await RepeatAsync(window);
            await Assert.That(grid.Range.AnchorRow).IsEqualTo(grid.Range.Row);
            await Assert.That(City(grid)).IsEqualTo("Tromso");
            Interface.Press(grid, PhysicalKey.A, RawInputModifiers.Control);
            rows = $"{rows};6|Molde";
            await RepeatAsync(window);
            await Assert.That((grid.Range.Top, grid.Range.Bottom)).IsEqualTo((0, grid.Source!.Count - 1));
        });
    }

    /// <summary>A command of a menu that was open during the change means the row for which it was opened.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OpenMenuMeansItsRow()
    {
        var rows = Before;
        await EditorWindow.RunAsync(sql => [new(sql, SessionReader.Rows(Columns, rows), 0)], async window =>
        {
            await window.ExecuteAsync(Read);
            var grid = window.Editor.Results.Grid;
            Interface.Focus(grid);
            Interface.Press(grid, PhysicalKey.ArrowDown);
            Interface.Press(grid, PhysicalKey.ArrowRight);
            var view = Command(grid, grid.Range.Row);
            rows = Added;
            await RepeatAsync(window);
            view.RaiseEvent(new(MenuItem.ClickEvent));
            await Interface.UntilAsync(() => window.Inspected.Text is not null);
            await Assert.That(window.Inspected.Text).IsEqualTo(Chosen);

            view = Command(grid, grid.Range.Row);
            rows = "1|Oslo";
            await RepeatAsync(window);
            view.RaiseEvent(new(MenuItem.ClickEvent));
            await Interface.UntilAsync(() => window.Latest == ResultGrid.NothingSelected);
        });
    }

    /// <summary>A command of an open menu does not mean another row when its row is gone, while another selected one stays.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OpenMenuMeansNoOtherRow()
    {
        var rows = Before;
        await EditorWindow.RunAsync(sql => [new(sql, SessionReader.Rows(Columns, rows), 0)], async window =>
        {
            await window.ExecuteAsync(Read);
            var grid = window.Editor.Results.Grid;
            Interface.Focus(grid);
            Interface.Press(grid, PhysicalKey.ArrowDown);
            Interface.Press(grid, PhysicalKey.ArrowDown, RawInputModifiers.Shift);
            var view = Command(grid, 1);
            rows = "1|Oslo;3|Tromso";
            await RepeatAsync(window);
            await Assert.That(City(grid)).IsEqualTo("Tromso");
            view.RaiseEvent(new(MenuItem.ClickEvent));
            await Interface.UntilAsync(() => window.Latest == ResultGrid.NothingSelected);
            await Assert.That(window.Inspected.Text).IsNull();
        });
    }

    /// <summary>Another view keeps the keyboard and a held button when the query is repeated.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OtherViewKeepsTheKeyboard()
    {
        var pressed = new List<OtherView>();
        var created = new List<OtherView>();
        await EditorWindow.RunAsync(
            static sql => [new(sql, SessionReader.Rows(Columns, Before), 0)],
            async window =>
            {
                await window.ExecuteAsync(Read);
                window.Choose(Other);
                var button = (Button)created[0].Child!;
                await Assert.That(button.Focus()).IsTrue();
                await RepeatAsync(window);
                await Assert.That(created.Count).IsEqualTo(1 + 1);
                await Assert.That(created[0].IsDisposed).IsTrue();
                await Assert.That(created[1].Child!.IsFocused).IsTrue();

                var held = HeldMouse.Press(created[1].Child!);
                await RepeatAsync(window);
                await Assert.That(created[1].IsEffectivelyVisible).IsTrue();
                held.Release();
                await Assert.That(pressed.Count).IsEqualTo(1);
                await Assert.That(pressed[0]).IsSameReferenceAs(created[1]);
                await Interface.UntilAsync(() => created.Count > 1 + 1);
                await Assert.That(created[^1].Child!.IsFocused).IsTrue();
            },
            new ResultPane(Other, static _ => true, _ => Create()));

        OtherView Create()
        {
            var button = new Button { Content = "Go on" };
            var view = new OtherView { Child = button };
            button.Click += (_, _) => pressed.Add(view);
            created.Add(view);
            return view;
        }
    }

    /// <summary>A view that can show new rows itself stays the same one until the user runs another query.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ViewGoesOnWithNewRows()
    {
        OtherView? view = null;
        var (created, updated) = (0, 0);
        await EditorWindow.RunAsync(
            static sql => [new(sql, SessionReader.Rows(Columns, Before), 0)],
            async window =>
            {
                await window.ExecuteAsync(Read);
                window.Choose(Other);
                await RepeatAsync(window);
                await Assert.That((created, updated)).IsEqualTo((1, 1));
                Interface.Find<ToggleSwitch>(window.Editor).IsChecked = false;
                await window.ExecuteAsync($"{Read} ORDER BY city");
                await Interface.UntilAsync(() => view!.IsDisposed);
                await Assert.That((created, updated)).IsEqualTo((1, 1));
            },
            new ResultPane(Other, static _ => true, _ => Create()) { Update = (_, _) => updated++ });

        OtherView Create()
        {
            created++;
            return view = new();
        }
    }

    /// <summary>Finds the command of a menu that shows a value.</summary>
    /// <param name="grid">Grid.</param>
    /// <param name="row">Selected row for which the menu opens.</param>
    /// <returns>The command.</returns>
    /// <exception cref="InvalidOperationException">The menu has no such command.</exception>
    private static MenuItem Command(ResultGrid grid, int row)
    {
        foreach (var item in grid.Menu!(new(GridTargetKind.Cell, row, grid.Range.Column, grid.Range)))
        {
            if (item is MenuItem { Header: "View value" } command)
            {
                return command;
            }
        }

        throw new InvalidOperationException("The menu has no such command.");
    }

    /// <summary>Reads the city in the current row.</summary>
    /// <param name="grid">Grid.</param>
    /// <returns>The city, or null when nothing is selected.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string? City(ResultGrid grid) => grid.Current is { } current ? (string?)grid.Source!.Row(current.Row)![1] : null;

    /// <summary>Repeats the query after a change of its tables.</summary>
    /// <param name="window">Window with the result.</param>
    /// <returns>A task that completes when the new rows are visible.</returns>
    private static async Task RepeatAsync(EditorWindow window)
    {
        Interface.Find<ToggleSwitch>(window.Editor).IsChecked = true;
        var results = window.Editor.Results;
        var (earlier, isSorted) = (results.Grid.Source, results.Grid.Sorts.Count != 0);
        window.Session.Change();
        await Interface.UntilAsync(() => !ReferenceEquals(results.Grid.Source, earlier) && results.Grid.Sorts.Count != 0 == isSorted);
        await window.FinishedAsync();
        Interface.Draw();
    }
}
