// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Input.Platform;
using ReactiveDB.UI.Data.Results;
using ReactiveDB.UI.Views;
using ReactiveUI.Primitives;

namespace ReactiveDB.UI.Tests.Views;

/// <summary>Checks the grid with keys and pointer input.</summary>
public sealed class GridTests
{
    /// <summary>Rows in a list that needs scrolling.</summary>
    private const int ManyRows = 1000;

    /// <summary>Columns that need scrolling.</summary>
    private const int ManyColumns = 40;

    /// <summary>Row outside the first view.</summary>
    private const int FarRow = 700;

    /// <summary>Column outside the first view.</summary>
    private const int FarColumn = 30;

    /// <summary>Pointer movement while a column is resized.</summary>
    private const int Drag = 60;

    /// <summary>Position of the third column.</summary>
    private const int Third = 2;

    /// <summary>Allowed difference between positions.</summary>
    private const double Tolerance = 0.01;

    /// <summary>First column name.</summary>
    private const string Id = "id";

    /// <summary>Second column name.</summary>
    private const string Name = "name";

    /// <summary>Third column name.</summary>
    private const string Note = "note";

    /// <summary>A few rows with a number, a name and a missing value.</summary>
    private static readonly object?[][] Few = [[1, "Tea", null], [2, "Coffee", null], [3, "a longer name", null]];

    /// <summary>Loading rows show placeholders, are requested once in each frame, and appear when they arrive.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ShowsLoadingRows()
    {
        using var rows = new PendingRows(ManyRows, Id, Name);
        await GridWindow.RunAsync(rows, async window =>
        {
            var width = window.Grid.Columns.Width(1);
            rows.Requests.Clear();
            window.Grid.InvalidateVisual();
            GridWindow.Draw();
            await Assert.That(rows.Requests.Count).IsGreaterThan(1);
            await Assert.That(rows.Requests.ContainsValue(1 + 1)).IsFalse();
            await Task.Run(rows.Load);
            GridWindow.Draw();
            await Assert.That(window.Grid.Columns.Width(1)).IsGreaterThan(width);
        });
    }

    /// <summary>Another run of a query keeps position, selection and widths, also while its rows are still arriving.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task KeepsViewForSameColumns()
    {
        using var first = Many(ManyRows);
        await GridWindow.RunAsync(first, static async window =>
        {
            window.Grid.GoTo(FarRow);
            window.Grid.Columns.Resize(0, Drag + Drag);
            var (offset, range) = (window.Grid.Offset, window.Grid.Range);
            using var second = Many(1);
            window.Grid.Show(second, true);
            await Assert.That(window.Grid.Offset.Y).IsEqualTo(0);
            second.Replace(Values(ManyRows));
            GridWindow.Draw();
            await Assert.That(window.Grid.Offset).IsEqualTo(offset);
            await Assert.That(window.Grid.Range).IsEqualTo(range);
            await Assert.That(window.Grid.Columns.Width(0)).IsEqualTo(Drag + Drag);
            using var other = new RowList(Name);
            window.Grid.Show(other, true);
            await Assert.That(window.Grid.Offset).IsEqualTo(default(Vector));
            await Assert.That(window.Grid.Columns.Count).IsEqualTo(1);
        });
    }

    /// <summary>A jump to the last cell still shows it after the rows there have arrived and made their columns wider.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ShowsLastCellAfterItsRowsArrive()
    {
        using var rows = new PendingRows(ManyRows, Array.ConvertAll(new int[ManyColumns], static _ => Id));
        await GridWindow.RunAsync(rows, async window =>
        {
            window.Press(PhysicalKey.End, RawInputModifiers.Control);
            GridWindow.Draw();
            await Assert.That(window.Grid.Current).IsEqualTo((ManyRows - 1, ManyColumns - 1));
            var width = window.Grid.Columns.Width(ManyColumns - 1);
            await Task.Run(rows.Load);
            GridWindow.Draw();
            await Assert.That(window.Grid.Columns.Width(ManyColumns - 1)).IsGreaterThan(width);
            await Assert.That(window.Grid.Offset.X + window.Grid.Viewport.Width).IsBetween(window.Grid.Columns.Total - Tolerance, window.Grid.Columns.Total + Tolerance);
        });
    }

    /// <summary>A column becomes wider when more rows arrive, but never after the user chose its width.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WidensForLaterRows()
    {
        using var rows = Many(1);
        await GridWindow.RunAsync(rows, async window =>
        {
            var width = window.Grid.Columns.Width(1);
            rows.Replace([.. Values(1), [1, "a name that is longer than the heading in every font"]]);
            GridWindow.Draw();
            await Assert.That(window.Grid.Columns.Width(1)).IsGreaterThan(width);
            var edge = Edge(window, 0);
            window.Window.MouseDown(edge, MouseButton.Left);
            window.Window.MouseMove(edge.WithX(edge.X - 1));
            window.Window.MouseUp(edge.WithX(edge.X - 1), MouseButton.Left);
            width = window.Grid.Columns.Width(0);
            rows.Replace(Values(ManyRows * ManyColumns));
            GridWindow.Draw();
            await Assert.That(window.Grid.Columns.Width(0)).IsEqualTo(width);
        });
    }

    /// <summary>A click on a column name asks for an order, which the header shows. Dragging or fitting an edge does not.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task HeaderSortsAndResizes()
    {
        using var rows = Create();
        await GridWindow.RunAsync(rows, static async window =>
        {
            var pressed = new List<(int Column, bool Add)>();
            window.Click(window.Header(1));
            await Assert.That(window.Grid.SelectedColumns).IsEquivalentTo([1]);
            await Assert.That(window.Grid.Range.Bottom).IsEqualTo(Few.Length - 1);
            using var subscription = window.Grid.HeaderPressed.Subscribe(pressed.Add);
            window.Click(window.Header(0));
            window.Click(window.Header(1), modifiers: RawInputModifiers.Shift);
            await Assert.That(string.Join(' ', pressed)).IsEqualTo("(0, False) (1, True)");
            window.Grid.Sorts = [new(0, true, 1), new(1, false, 1 + 1)];
            GridWindow.Draw();

            var edge = Edge(window, 1);
            var width = window.Grid.Columns.Width(1);
            window.Window.MouseDown(edge, MouseButton.Left);
            window.Window.MouseMove(edge.WithX(edge.X + Drag));
            window.Window.MouseUp(edge.WithX(edge.X + Drag), MouseButton.Left);
            await Assert.That(window.Grid.Columns.Width(1)).IsBetween(width + Drag - 1, width + Drag + 1);
            edge = Edge(window, 1);
            window.Click(edge);
            window.Click(edge);
            await Assert.That(window.Grid.Columns.Width(1)).IsBetween(width - 1, width + 1);
            await Assert.That(pressed.Count).IsEqualTo(1 + 1);
        });
    }

    /// <summary>Hidden columns are skipped by keys, copying and the selection, and frozen columns stay while others scroll.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task HidesAndFreezesColumns()
    {
        using var rows = Create();
        await GridWindow.RunAsync(rows, static async window =>
        {
            window.Grid.HideColumn(1);
            window.Press(PhysicalKey.ArrowRight);
            await Assert.That(window.Grid.Current).IsEqualTo((0, Third));
            window.Press(PhysicalKey.A, RawInputModifiers.Control);
            await Assert.That(window.Grid.SelectedColumns).IsEquivalentTo([0, Third]);
            window.Grid.ShowColumns();
            await Assert.That(window.Grid.Columns.Count).IsEqualTo(Few[0].Length);
        });

        using var wide = new PendingRows(ManyRows, Array.ConvertAll(new int[ManyColumns], static _ => Name));
        wide.Load();
        await GridWindow.RunAsync(wide, static async window =>
        {
            window.Grid.FreezeColumns(0);
            window.Grid.Select(FarRow, FarColumn);
            GridWindow.Draw();
            await Assert.That(window.Grid.Offset.X).IsGreaterThan(0);
            await Assert.That(window.Grid.ScrolledArea.Clip.X - window.Grid.FrozenArea.Clip.Right).IsBetween(-Tolerance, Tolerance);
            window.Click(window.Cell(FarRow, 0));
            await Assert.That(window.Grid.Current).IsEqualTo((FarRow, 0));
            await Assert.That(window.Grid.Offset.X).IsGreaterThan(0);
            window.Click(window.Cell(FarRow, FarColumn));
            await Assert.That(window.Grid.Current).IsEqualTo((FarRow, FarColumn));
            window.Grid.FreezeColumns(-1);
            await Assert.That(window.Grid.Columns.Frozen).IsEqualTo(0);
        });
    }

    /// <summary>Right click, Shift+F10 and the header open menus for the place they were used at.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OpensMenuForEachPlace()
    {
        using var rows = Create();
        await GridWindow.RunAsync(rows, async window =>
        {
            var targets = new List<GridTarget>();
            var command = Build.Command(Note, static () => { });
            window.Panel.Commands = target =>
            {
                if (target is { Kind: GridTargetKind.Header, Row: >= 0 })
                {
                    // The menu of a cell contains the commands of its column.
                    return [];
                }

                targets.Add(target);
                command = Build.Command(Note, static () => { });
                return [command];
            };
            window.Click(window.Cell(1, 1), MouseButton.Right);
            await Assert.That((targets[^1].Kind, targets[^1].Row, targets[^1].Column)).IsEqualTo((GridTargetKind.Cell, 1, 1));
            await Assert.That(window.Grid.Current).IsEqualTo((1, 1));
            ((ContextMenu)command.Parent!).Close();
            window.Press(PhysicalKey.ArrowUp);

            // Shift is released first, as many people do.
            window.Window.KeyPressQwerty(PhysicalKey.F10, RawInputModifiers.Shift);
            window.Window.KeyReleaseQwerty(PhysicalKey.F10, RawInputModifiers.None);
            Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            await Assert.That((targets[^1].Kind, targets[^1].Row, targets[^1].Column)).IsEqualTo((GridTargetKind.Cell, 0, 1));
            ((ContextMenu)command.Parent!).Close();
            window.Press(PhysicalKey.ContextMenu);
            await Assert.That(targets.Count).IsEqualTo(Few.Length);
            ((ContextMenu)command.Parent!).Close();
            window.Click(window.Header(Third), MouseButton.Right);
            await Assert.That((targets[^1].Kind, targets[^1].Column)).IsEqualTo((GridTargetKind.Header, Third));
            ((ContextMenu)command.Parent!).Close();
            window.Click(window.Cell(1, 0).WithX(1), MouseButton.Right);
            await Assert.That((targets[^1].Kind, targets[^1].Row)).IsEqualTo((GridTargetKind.Row, 1));
            await Assert.That(window.Grid.SelectedColumns.Length).IsEqualTo(Few[0].Length);
        });
    }

    /// <summary>A long copy that ends after a newer one does not take its place in the clipboard.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LateCopyDoesNotReplaceNewerOne()
    {
        using var rows = Create();
        var reading = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await GridWindow.RunAsync(new HeldRows(rows, (from, to) => to - from > 1 ? reading.Task : Task.CompletedTask), async window =>
        {
            window.Grid.SelectAll();
            var late = window.Panel.CopyAsync(CopyStyle.Plain);
            window.Grid.Select(0, 1);
            await window.Panel.CopyAsync(CopyStyle.Plain);
            reading.SetResult();
            await late;
            await Assert.That(await TopLevel.GetTopLevel(window.Grid)!.Clipboard!.TryGetTextAsync()).IsEqualTo("Tea");
            await Assert.That(window.Reports).IsEquivalentTo(["Copied 1 value."]);
        });
    }

    /// <summary>A search that ends after the user has selected another cell says where the text is and leaves the selection as it is.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LateSearchKeepsTheSelection()
    {
        using var rows = Create();
        var reading = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await GridWindow.RunAsync(new HeldRows(rows, (_, _) => reading.Task), async window =>
        {
            window.Press(PhysicalKey.F, RawInputModifiers.Control);
            window.Window.KeyTextInput("Coffee");
            window.Press(PhysicalKey.Enter);
            window.Grid.Select(Third, 0);
            reading.SetResult();
            var bar = Interface.Find<GridFindBar>(window.Panel);
            await Interface.UntilAsync(() => bar.Outcome == "Found in row 2");
            await Assert.That(window.Grid.Current).IsEqualTo((Third, 0));
        });
    }

    /// <summary>Enter on a row that has not arrived says so, and opens the value afterwards.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExplainsMissingRow()
    {
        using var rows = new PendingRows(1, Id);
        await GridWindow.RunAsync(rows, async window =>
        {
            var opened = new List<object?>();
            using var subscription = window.Grid.Opened.Subscribe(cell => opened.Add(cell.Value));
            window.Press(PhysicalKey.Enter);
            await Assert.That(window.Reports).IsEquivalentTo(["This row is still loading. Try again in a moment."]);
            rows.Load();
            window.Press(PhysicalKey.Enter);
            await Assert.That($"{opened[0]}").IsEqualTo("value 0 of column 0");
        });
    }

    /// <summary>The find bar moves to matching cells in both directions and to rows, and explains wrong input.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FindsTextAndRows()
    {
        using var rows = Create();
        await GridWindow.RunAsync(rows, async window =>
        {
            window.Press(PhysicalKey.F, RawInputModifiers.Control);
            window.Window.KeyTextInput("o");
            window.Press(PhysicalKey.Enter);
            await Interface.UntilAsync(() => window.Grid.Current == (1, 1));
            window.Press(PhysicalKey.F3);
            await Interface.UntilAsync(() => window.Grid.Current == (Third, 1));
            window.Press(PhysicalKey.F3, RawInputModifiers.Shift);
            await Interface.UntilAsync(() => window.Grid.Current == (1, 1));
            await Assert.That(await window.Grid.FindAsync("nothing like this", true, CancellationToken.None)).IsNegative();
            window.Press(PhysicalKey.G, RawInputModifiers.Control);
            window.Window.KeyTextInput("x");
            window.Press(PhysicalKey.Enter);
            await Assert.That(Interface.Find<TextBlock>(window.Panel, static text => text.Text?.StartsWith("Enter a row", StringComparison.Ordinal) is true).IsVisible).IsTrue();
            window.Press(PhysicalKey.G, RawInputModifiers.Control);
            window.Window.KeyTextInput("3");
            window.Press(PhysicalKey.Enter);
            await Assert.That(window.Grid.Current).IsEqualTo((Third, 1));
            await Assert.That(window.Grid.IsFocused).IsTrue();
        });
    }

    /// <summary>An editable grid asks for changes, and an editor covers its cell while the grid scrolls.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EditsInPlace()
    {
        using var rows = Many(ManyRows);
        await GridWindow.RunAsync(rows, async window =>
        {
            var opened = 0;
            var edits = new List<GridEdit>();
            using var opening = window.Grid.Opened.Subscribe(_ => opened++);
            using var editing = window.Grid.EditRequested.Subscribe(edits.Add);
            window.Press(PhysicalKey.Enter);
            await Assert.That(opened).IsEqualTo(1);
            window.Grid.IsEditable = true;
            window.Grid.Marks = new PlainMarks();
            GridWindow.Draw();
            await Assert.That(((PlainMarks)window.Grid.Marks).Requests).IsGreaterThan(0);
            window.Press(PhysicalKey.F2);
            window.Window.KeyTextInput("7");
            window.Click(window.Cell(1, 1));
            window.Click(window.Cell(1, 1));
            await Assert.That(string.Join(' ', edits.ConvertAll(static edit => $"{edit.Row}/{edit.Column}/{edit.Text}"))).IsEqualTo("0/0/ 0/0/7 1/1/");
            await Assert.That(opened).IsEqualTo(1);

            var editor = new TextBox();
            window.Grid.ShowEditor(editor, FarRow, 1);
            GridWindow.Draw();
            await Assert.That(editor.IsFocused).IsTrue();
            await Assert.That(window.Grid.Bounds.Height).IsGreaterThanOrEqualTo(editor.Bounds.Bottom);
            var top = editor.Bounds.Y;
            await Assert.That(top - window.Grid.Top(FarRow)).IsBetween(-Tolerance, Tolerance);
            window.Window.KeyTextInput("x");
            await Assert.That(editor.Text).IsEqualTo("x");
            window.Grid.Offset += new Vector(0, window.Grid.RowHeight);
            GridWindow.Draw();
            await Assert.That(top - window.Grid.RowHeight - editor.Bounds.Y).IsBetween(-Tolerance, Tolerance);
            var width = editor.Bounds.Width;
            editor.Text = new('m', Drag);
            GridWindow.Draw();
            await Assert.That(editor.Bounds.Width).IsGreaterThan(width);
            await Assert.That(window.Grid.Bounds.Width).IsGreaterThanOrEqualTo(editor.Bounds.Right);
            window.Grid.CloseEditor();
            await Assert.That(window.Grid.IsFocused).IsTrue();
            await Assert.That(window.Grid.Editor).IsNull();
        });
    }

    /// <summary>A value that cannot be saved keeps its color while its cell is current.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CurrentCellKeepsItsError()
    {
        using var rows = Many(ManyRows);
        await GridWindow.RunAsync(rows, static async window =>
        {
            window.Grid.Marks = new PlainMarks();
            window.Grid.Select(0, 1);
            GridWindow.Draw();
            var edge = window.Cell(0, 1).WithX(window.Grid.Gutter + window.Grid.Columns.Left(1) + 1);
            await Assert.That(window.ColorAt(edge)).IsEqualTo(((Avalonia.Media.ISolidColorBrush)window.Grid.Danger!).Color);
        });
    }

    /// <summary>The selection is summarized after it changed, and copied with its column names.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SummarizesAndCopiesSelection()
    {
        using var rows = Create();
        await GridWindow.RunAsync(rows, async window =>
        {
            window.Press(PhysicalKey.ArrowDown, RawInputModifiers.Shift);
            window.Press(PhysicalKey.ArrowRight, RawInputModifiers.Shift);
            await Interface.UntilAsync(() => window.Panel.Summary.Text is "4 cells, sum 3, average 1.5, minimum 1, maximum 2");
            window.Press(PhysicalKey.C, RawInputModifiers.Control | RawInputModifiers.Shift);
            await Interface.UntilAsync(() => window.Reports.Count != 0);
            await Assert.That(window.Reports[0]).IsEqualTo("Copied 4 values.");
            var text = await TopLevel.GetTopLevel(window.Grid)!.Clipboard!.TryGetTextAsync();
            await Assert.That(text!.ReplaceLineEndings("\n")).IsEqualTo("id\tname\n1\tTea\n2\tCoffee");

            // Alt Gr types characters such as ą and ć on a Polish keyboard of Windows.
            window.Press(PhysicalKey.A, RawInputModifiers.Control | RawInputModifiers.Alt);
            window.Press(PhysicalKey.C, RawInputModifiers.Control | RawInputModifiers.Alt);
            await Assert.That(window.Grid.SelectedColumns).IsEquivalentTo([0, 1]);
            await Assert.That(window.Reports.Count).IsEqualTo(1);
            window.Press(PhysicalKey.Home);
            await Interface.UntilAsync(() => window.Panel.Summary.Text is "");
        });
    }

    /// <summary>Screen readers receive the size of the grid and the current cell.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DescribesGridToScreenReaders()
    {
        using var rows = Create();
        await GridWindow.RunAsync(rows, async window =>
        {
            var peer = (ResultGridPeer)ControlAutomationPeer.CreatePeerForElement(window.Grid);
            var values = new List<object?>();
            peer.PropertyChanged += (_, change) => values.Add(change.NewValue);
            await Assert.That(peer.GetAutomationControlType()).IsEqualTo(AutomationControlType.DataGrid);
            await Assert.That(peer.GetName()).IsEqualTo("Results, 3 rows, 3 columns");
            await Assert.That(peer.IsReadOnly).IsTrue();
            window.Press(PhysicalKey.ArrowDown);
            window.Press(PhysicalKey.ArrowRight);
            await Assert.That(values[^1]).IsEqualTo("name: Coffee, row 2");
            window.Press(PhysicalKey.End);
            await Assert.That(peer.Value).IsEqualTo("note: null, row 2");
        });
    }

    /// <summary>Finds the right edge of a column name.</summary>
    /// <param name="window">Window.</param>
    /// <param name="position">Column position.</param>
    /// <returns>Position in the window.</returns>
    private static Point Edge(GridWindow window, int position)
    {
        var header = window.Header(position);
        return header.WithX(window.Grid.Gutter + window.Grid.Columns.Left(position + 1) - 1);
    }

    /// <summary>Creates a few rows.</summary>
    /// <returns>The rows.</returns>
    private static RowList Create()
    {
        var rows = new RowList(Id, Name, Note);
        rows.Replace(Few);
        return rows;
    }

    /// <summary>Creates many rows.</summary>
    /// <param name="count">Number of rows.</param>
    /// <returns>The rows.</returns>
    private static RowList Many(int count)
    {
        var rows = new RowList(Id, Name);
        rows.Replace(Values(count));
        return rows;
    }

    /// <summary>Creates values with their row number.</summary>
    /// <param name="count">Number of rows.</param>
    /// <returns>The values.</returns>
    private static object?[][] Values(int count)
    {
        var values = new object?[count][];
        for (var index = 0; index < count; index++)
        {
            values[index] = [index, $"name {index}"];
        }

        return values;
    }
}
