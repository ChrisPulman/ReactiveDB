// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Charts;
using ReactiveDB.UI.Features;
using ReactiveDB.UI.Features.Charts;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Charts;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Charts;

namespace ReactiveDB.UI.Tests.Views.Charts;

/// <summary>Checks the live dashboard.</summary>
public sealed class DashboardTests
{
    /// <summary>Statements that create a small table.</summary>
    private const string Script = "CREATE TABLE sales (city VARCHAR, total INTEGER); INSERT INTO sales VALUES ('Oslo', 3), ('Rome', 9), ('Lima', 5);";

    /// <summary>Usual window width.</summary>
    private const double UsualWidth = 1280;

    /// <summary>Usual window height.</summary>
    private const double UsualHeight = 860;

    /// <summary>Distance from a corner that changes the size.</summary>
    private const double Corner = 5;

    /// <summary>Width and height of large tiles.</summary>
    private const int Large = 2;

    /// <summary>Names that differ from the earlier one in their case, and then in more.</summary>
    private static readonly string[] Names = ["DASHBOARD", "Sales of the year"];

    /// <summary>Place in the title of a tile.</summary>
    private static readonly Point TitlePlace = new(40, 16);

    /// <summary>The shortcut opens the page, the dialog adds a tile with the keyboard, and a commit changes its number.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TileFollowsTheData() => Interface.RunAsync(static async view =>
    {
        var session = await ChartWindow.OpenAsync(view);
        _ = await session.ExecuteAsync(Script, default);
        Interface.Press(view, PhysicalKey.B, RawInputModifiers.Control | RawInputModifiers.Shift);
        await Interface.UntilAsync(() => view.Shell.Pages.Current is DashboardPage);
        await Assert.That(string.Join('\n', LayoutCheck.Problems(view))).IsEmpty();
        Interface.Press(view, PhysicalKey.Enter);
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        await Assert.That(string.Join('\n', LayoutCheck.Problems(view))).IsEmpty();
        Interface.Type(view, "Total sales");
        Interface.Press(view, PhysicalKey.Tab);
        Interface.Press(view, PhysicalKey.Tab);
        Interface.Type(view, "SELECT sum(total) FROM sales");
        Interface.Click(view.Shell.Dialogs, "Add tile");
        var board = ((DashboardPage)view.Shell.Pages.Current!).Board;
        await Interface.UntilAsync(() => board.Dashboard.Tiles.Count == 1);
        var tile = board.Tile(board.Dashboard.Tiles[0].Id)!;
        await Interface.UntilAsync(() => tile.Body?.Number == "17");
        await Assert.That(tile.IsFocused).IsTrue();
        _ = await session.ExecuteAsync("INSERT INTO sales VALUES ('Bern', 1000);", default);
        await Interface.UntilAsync(() => tile.Body?.Number == "1,017");
        await Assert.That(TileText.Trend(tile.State.Result!)).IsEqualTo("Up 1,000 from 17");
        view.UpdateLayout();
        await Assert.That(Interface.Find<TrendLine>(tile).Bounds.Height).IsGreaterThan(Corner);
        await Assert.That(tile.Status).StartsWith("Updated ");
    });

    /// <summary>The bar whose value the user reads stays selected at its new place when the tile has new rows, and no other one replaces it when it is gone.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task BarStaysSelected() => Interface.RunAsync(static async view =>
    {
        const string bar = "Rome";
        var board = await OpenAsync(view);
        var tile = board.Tile("b")!;
        await Interface.UntilAsync(() => tile.Body?.Chart?.Model is not null);
        var chart = tile.Body!.Chart!;
        Interface.Focus(chart);
        for (var steps = chart.Model!.X.Categories.Length; steps > 0 && !chart.SelectionText.Contains(bar, StringComparison.Ordinal); steps--)
        {
            Interface.Press(view, PhysicalKey.ArrowRight);
        }

        await Assert.That(chart.SelectionText).Contains(bar);
        await ChangeAsync(view, chart, "DELETE FROM sales; INSERT INTO sales VALUES ('Bern', 4), ('Oslo', 3), ('Lima', 5), ('Rome', 1234);");
        await Assert.That(chart.SelectionText).Contains(bar);
        await Assert.That(chart.SelectionText).Contains("1,234");
        await ChangeAsync(view, chart, "DELETE FROM sales WHERE city = 'Rome';");
        await Assert.That(chart.SelectionText).IsEmpty();
    });

    /// <summary>The row that the user has selected in a tile stays selected at its new place, and no other one replaces it when it is gone.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RowStaysSelected() => Interface.RunAsync(static async view =>
    {
        const int last = 3;
        var board = await OpenAsync(view);
        var session = view.Shell.Sources.Items[0];
        var tile = board.Tile("c")!;
        await Interface.UntilAsync(() => tile.State.Result is not null);
        var grid = tile.Body!.Grid!;
        Interface.Focus(grid);
        Interface.Press(view, PhysicalKey.ArrowDown);
        await Assert.That(grid.Range.Row).IsEqualTo(1);
        _ = await session.ExecuteAsync("DELETE FROM sales; INSERT INTO sales VALUES ('Bern', 4), ('Oslo', 3), ('Lima', 5), ('Rome', 1234);", default);
        await Interface.UntilAsync(() => tile.State.Result!.Rows.Length > last);
        await Assert.That((grid.Range.Top, grid.Range.Bottom)).IsEqualTo((last, last));
        await Assert.That(grid.IsReleased).IsFalse();
        _ = await session.ExecuteAsync("DELETE FROM sales WHERE city = 'Rome';", default);
        await Interface.UntilAsync(() => tile.State.Result!.Rows.Length == last);
        await Assert.That(grid.IsReleased).IsTrue();
    });

    /// <summary>The button that opens a source disappears when the source is open, and leaves the keyboard in its tile.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OpenedSourceKeepsTheKeyboard() => Interface.RunAsync(static async view =>
    {
        var board = await OpenAsync(view);
        var tile = board.Tile("c")!;
        await Interface.UntilAsync(() => tile.State.Result is not null);
        var state = tile.State;
        tile.Show(state with { IsMissing = true });
        view.UpdateLayout();
        await Assert.That(Interface.Find<Button>(tile, static button => button is { Content: "Open source", IsEffectivelyVisible: true }).Focus()).IsTrue();
        tile.Show(state);
        await Assert.That(tile.IsFocused).IsTrue();
    });

    /// <summary>Another tile has the keyboard as soon as one is removed, and not later when the file is written.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RemovedTilePassesTheKeyboardOn() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        var store = new DashboardStore(directory.Path);
        var board = await OpenAsync(view, store);
        _ = board.Tile("b")!.Focus(NavigationMethod.Tab);
        Interface.Press(view, PhysicalKey.Delete);
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        List<bool> isHere = [];

        // This follows the removal at once. The file is written later.
        store.Changed += (_, _) => Dispatcher.UIThread.Post(Look, DispatcherPriority.Send);
        Interface.Click(view.Shell.Dialogs, "Remove");
        await Interface.UntilAsync(() => isHere.Count != 0);
        await Assert.That(Order(board)).IsEqualTo("ac");
        await Assert.That(isHere[0]).IsTrue();
        await store.FlushAsync();

        void Look() => isHere.Add(FocusFinder.IsWithin(board.Board));
    });

    /// <summary>Keys and the pointer move, resize and remove tiles.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task KeysAndPointerArrangeTiles() => Interface.RunAsync(static async view =>
    {
        Interface.Resize(view, UsualWidth, UsualHeight);
        var board = await OpenAsync(view);
        var second = board.Tile("b")!;
        _ = second.Focus(NavigationMethod.Tab);
        Interface.Press(view, PhysicalKey.ArrowLeft, RawInputModifiers.Control);
        await Assert.That(Order(board)).IsEqualTo("bac");
        await Assert.That(second.IsFocused).IsTrue();
        Interface.Press(view, PhysicalKey.ArrowRight, RawInputModifiers.Meta);
        await Assert.That(Order(board)).IsEqualTo("abc");
        Interface.Press(view, PhysicalKey.ArrowLeft, RawInputModifiers.Meta);
        await Assert.That(Order(board)).IsEqualTo("bac");
        Interface.Press(view, PhysicalKey.ArrowLeft, RawInputModifiers.Shift);
        Interface.Press(view, PhysicalKey.ArrowUp, RawInputModifiers.Shift);
        await Assert.That((second.Tile.Width, second.Tile.Height)).IsEqualTo((1, 1));
        Interface.Press(view, PhysicalKey.ArrowRight);
        await Assert.That(board.Tile("a")!.IsFocused).IsTrue();
        Drag(second, TitlePlace, board.Tile("c")!, TitlePlace);
        await Assert.That(Order(board)).IsEqualTo("acb");
        var last = board.Tile("b")!;
        Drag(last, new(last.Bounds.Width - Corner, last.Bounds.Height - Corner), last, new((last.Bounds.Width * Large) + Corner, last.Bounds.Height - Corner));
        await Assert.That(last.Tile.Width).IsEqualTo(Large);
        _ = last.Focus(NavigationMethod.Tab);
        Interface.Press(view, PhysicalKey.Delete);
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        Interface.Click(view.Shell.Dialogs, "Remove");
        await Interface.UntilAsync(() => Order(board) == "ac");
    });

    /// <summary>The queries stop while another page is visible.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task HiddenDashboardIsPaused() => Interface.RunAsync(static async view =>
    {
        var board = await OpenAsync(view);
        await Assert.That(board.IsRunning).IsTrue();
        view.Shell.OpenEditor!(view.Shell.Sources.Items[0], string.Empty, null);
        await Assert.That(board.IsRunning).IsFalse();
        await view.Shell.Commands.RunAsync(DashboardFeature.Open);
        await Assert.That(board.IsRunning).IsTrue();
        var closed = view.Shell.Sources.CloseAsync(view.Shell.Sources.Items[0]);
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        await Interface.SubmitAsync(view.Shell.Dialogs, $"Discard {view.Shell.Sources.Items[0].Name}");
        await Assert.That(await closed).IsTrue();
        await Interface.UntilAsync(() => board.Tile("a")?.State.IsMissing is true);
        await Assert.That(board.Tile("a")!.Status).Contains("is not open");
    });

    /// <summary>A chart of a result becomes a tile with the same settings.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ResultBecomesATile() => Interface.RunAsync(static async view =>
    {
        var session = await ChartWindow.OpenAsync(view);
        _ = await session.ExecuteAsync(Script, default);
        _ = await ChartWindow.QueryAsync(view, session, "SELECT city, total FROM sales");
        var pane = ChartWindow.Choose<ChartPane>(view, ChartsFeature.ChartTitle);
        await Interface.UntilAsync(() => pane.View.Model is not null);
        await pane.ApplyAsync(pane.Settings! with { Kind = ChartKind.HorizontalBar });
        var added = view.Shell.Commands.RunAsync(CommandIds.AddToDashboard);
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        await Interface.SubmitAsync(view.Shell.Dialogs, added, "Add tile");
        await view.Shell.Commands.RunAsync(DashboardFeature.Open);
        var board = ((DashboardPage)view.Shell.Pages.Current!).Board;
        var tile = board.Tile(board.Dashboard.Tiles[0].Id)!;
        await Interface.UntilAsync(() => tile.Body?.Chart?.Model is not null);
        await Assert.That(tile.Body!.Chart!.Model!.Settings.Kind).IsEqualTo(ChartKind.HorizontalBar);
    });

    /// <summary>A name that differs only in its case is a new name, and the page stays open with it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RenamesTheDashboard() => Interface.RunAsync(static async view =>
    {
        _ = await OpenAsync(view);
        foreach (var name in Names)
        {
            var renamed = ((DashboardPage)view.Shell.Pages.Current!).Board.RenameAsync();
            await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
            Interface.Press(view, PhysicalKey.A, RawInputModifiers.Control);
            Interface.Type(view, name);
            await Interface.SubmitAsync(view.Shell.Dialogs, renamed);
            var board = ((DashboardPage)view.Shell.Pages.Current!).Board;
            await Assert.That(board.Dashboard.Name).IsEqualTo(name);
            await Assert.That(board.Dashboard.Tiles.Count).IsEqualTo(Large + 1);
            await Assert.That(view.Shell.Pages.Items.Count).IsEqualTo(1);
            await Assert.That(board.IsRunning).IsTrue();
        }
    });

    /// <summary>The page with the earlier name is gone before the new name is stored, so that no change of its tiles can get lost.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RenamedPageTakesNoChanges() => Interface.RunAsync(static async view =>
    {
        var store = new DashboardStore(null);
        var board = await OpenAsync(view, store);
        var name = Names[^1];
        List<int> pages = [];
        store.Changed += (_, changed) =>
        {
            if (changed == name)
            {
                pages.Add(view.Shell.Pages.Items.Count);
            }
        };
        var renamed = board.RenameAsync();
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        Interface.Press(view, PhysicalKey.A, RawInputModifiers.Control);
        Interface.Type(view, name);
        await Interface.SubmitAsync(view.Shell.Dialogs, renamed);
        await Assert.That(pages.Count).IsGreaterThan(0);
        await Assert.That(pages[0]).IsEqualTo(0);
        await Assert.That(((DashboardPage)view.Shell.Pages.Current!).Board.Dashboard.Name).IsEqualTo(name);
    });

    /// <summary>The tiles fit into every window.</summary>
    /// <param name="width">Window width.</param>
    /// <param name="height">Window height.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(640, 420)]
    [Arguments(1024, 700)]
    [Arguments(1920, 1080)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FitsTheWindow(int width, int height) => Interface.RunAsync(async view =>
    {
        Interface.Resize(view, width, height);
        var board = await OpenAsync(view);
        await Interface.UntilAsync(() => board.Tile("c")?.State.Result is not null);
        await Assert.That(string.Join('\n', LayoutCheck.Problems(view))).IsEmpty();
    });

    /// <summary>Opens a dashboard with three tiles.</summary>
    /// <param name="view">Main view.</param>
    /// <returns>The board.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task<DashboardView> OpenAsync(MainView view) => OpenAsync(view, new(null));

    /// <summary>Stores a dashboard with three tiles and opens it.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="store">Stored dashboards.</param>
    /// <returns>The board.</returns>
    private static async Task<DashboardView> OpenAsync(MainView view, DashboardStore store)
    {
        var session = await ChartWindow.OpenAsync(view);
        _ = await session.ExecuteAsync(Script, default);
        var source = TileSource.Of(session);
        const string rows = "SELECT city, total FROM sales";
        await store.SaveAsync(new(
            DashboardStore.FirstName,
            [
                new("a", "Total", TileKind.Number, source, "SELECT sum(total) FROM sales"),
                new("b", "Cities", TileKind.Chart, source, rows, null, Large, Large),
                new("c", "Rows", TileKind.Table, source, rows, null, Large, 1),
            ]));
        return DashboardPage.Open(view.Shell, store, DashboardStore.FirstName).Board;
    }

    /// <summary>Changes the table and waits until a chart shows the new rows.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="chart">Chart of a tile.</param>
    /// <param name="sql">Script.</param>
    /// <returns>Completion when the chart is new.</returns>
    private static async Task ChangeAsync(MainView view, ChartView chart, string sql)
    {
        var earlier = chart.Model;
        _ = await view.Shell.Sources.Items[0].ExecuteAsync(sql, default);
        await Interface.UntilAsync(() => !ReferenceEquals(chart.Model, earlier));
    }

    /// <summary>Lists the tiles in reading order.</summary>
    /// <param name="board">Board.</param>
    /// <returns>The identities.</returns>
    private static string Order(DashboardView board)
    {
        var text = new System.Text.StringBuilder();
        foreach (var child in board.Board.Children)
        {
            _ = text.Append(((TileView)child).Tile.Id);
        }

        return text.ToString();
    }

    /// <summary>Drags with the left button.</summary>
    /// <param name="from">Control at the start.</param>
    /// <param name="start">Place in the first control.</param>
    /// <param name="to">Control at the end.</param>
    /// <param name="end">Place in the second control.</param>
    private static void Drag(Control from, Point start, Control to, Point end)
    {
        var window = TopLevel.GetTopLevel(from)!;
        var (first, last) = (from.TranslatePoint(start, window)!.Value, to.TranslatePoint(end, window)!.Value);
        window.MouseDown(first, MouseButton.Left);
        window.MouseMove(new Rect(first, last).Center);
        window.MouseMove(last);
        window.MouseUp(last, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }
}
