// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using ReactiveDB.UI.Features;
using ReactiveDB.UI.Features.Model;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Tests.Features.Design;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Model;

namespace ReactiveDB.UI.Tests.Features.Model;

/// <summary>Uses a diagram while its tables are read or arranged again.</summary>
public sealed class DiagramRefreshTests
{
    /// <summary>Tables of the example.</summary>
    private const string Script = """
        CREATE TABLE customers (id INTEGER PRIMARY KEY, name VARCHAR);
        CREATE TABLE stores (id INTEGER PRIMARY KEY, city VARCHAR);
        CREATE TABLE orders (id INTEGER PRIMARY KEY, customer_id INTEGER REFERENCES customers(id), store_id INTEGER REFERENCES stores(id));
        """;

    /// <summary>Another table, which comes before all others.</summary>
    private const string Accounts = "CREATE TABLE accounts (id INTEGER PRIMARY KEY)";

    /// <summary>Table that refers to others.</summary>
    private const string Orders = "orders";

    /// <summary>Table that orders refer to.</summary>
    private const string Customers = "customers";

    /// <summary>Another table that orders refer to.</summary>
    private const string Stores = "stores";

    /// <summary>All tables after the change.</summary>
    private const string All = "accounts,customers,orders,stores";

    /// <summary>Tables that are left when the stores are hidden after the change.</summary>
    private const string Shown = "accounts,customers,orders";

    /// <summary>Number of tables before the change.</summary>
    private const int Before = 3;

    /// <summary>Number of tables after the change.</summary>
    private const int After = 4;

    /// <summary>Failure of a read.</summary>
    private const string Failure = "The connection is gone.";

    /// <summary>Button that is only shown instead of a diagram.</summary>
    private const string Retry = "Try again";

    /// <summary>Tables that are left without the stores.</summary>
    private const string Rest = "customers,orders";

    /// <summary>First part of a drag.</summary>
    private static readonly Point Start = new(20, 30);

    /// <summary>Second part of a drag.</summary>
    private static readonly Point Movement = new(40, 60);

    /// <summary>A new table that comes before the selected one does not change what the keys act on.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SelectionStaysWithItsTable() => Interface.RunAsync(static async view =>
    {
        var (session, pane) = await OpenAsync(view);
        pane.Canvas.Select(DiagramProbe.Find(pane.Canvas, Orders));
        await AddAccountsAsync(view, session);
        await Interface.UntilAsync(() => DiagramProbe.Titles(pane.Canvas) is All);
        await Assert.That(pane.Canvas.Selected?.Title).IsEqualTo(Orders);
        await Assert.That(view.Shell.Pages.Current!.Item!.Name).IsEqualTo(Orders);
    });

    /// <summary>Tables that were chosen while newer ones were read behind the dialog are the ones that are shown.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ChosenTablesStayDuringARefresh() => Interface.RunAsync(static async view =>
    {
        var (session, pane) = await OpenAsync(view);
        var choosing = pane.ChooseAsync();
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        Interface.Type(view, Stores);
        Interface.Press(view, PhysicalKey.ArrowDown);
        Interface.Press(view, PhysicalKey.Space);
        await AddAccountsAsync(view, session);
        await Interface.UntilAsync(() => DiagramProbe.Titles(pane.Canvas) is All);
        Interface.Click(Interface.Find<DialogLayer>(view), "Show");
        await choosing;
        await Interface.UntilAsync(() => pane.Canvas.Scene!.Boxes.Count == Before - 1);
        await Assert.That(DiagramProbe.Titles(pane.Canvas)).IsEqualTo(Rest);
    });

    /// <summary>A menu that was opened before newer tables were read acts on its own table.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task MenusStayWithTheirTable() => Interface.RunAsync(static async view =>
    {
        var (session, pane) = await OpenAsync(view);
        var menu = pane.Canvas.Menu!(DiagramProbe.Find(pane.Canvas, Stores), null);
        await AddAccountsAsync(view, session);
        await Interface.UntilAsync(() => DiagramProbe.Titles(pane.Canvas) is All);
        Choose(menu, "Hide from this diagram");
        await Interface.UntilAsync(() => pane.Canvas.Scene!.Boxes.Count == Before);
        await Assert.That(DiagramProbe.Titles(pane.Canvas)).IsEqualTo(Shown);
    });

    /// <summary>Other commands of the diagram do not stop the read, and what they changed stays.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ReadsContinueBesideOtherCommands() => Interface.RunAsync(static async view =>
    {
        var (session, pane) = await OpenAsync(view);
        var reading = session.Hold(nameof(session.DatabaseModelAsync));
        await AddAccountsAsync(view, session);
        await Interface.UntilAsync(() => reading.IsReached);
        Interface.Click(pane, "Keys only");
        await Interface.UntilAsync(() => DiagramProbe.Find(pane.Canvas, Stores).Columns.Count == 1);
        reading.Open();
        await Interface.UntilAsync(() => DiagramProbe.Titles(pane.Canvas) is All);
        await Assert.That(DiagramProbe.Find(pane.Canvas, Stores).Columns.Count).IsEqualTo(1);

        reading = session.Hold(nameof(session.DatabaseModelAsync));
        _ = await session.ExecuteAsync("CREATE TABLE bills (id INTEGER PRIMARY KEY)", CancellationToken.None);
        await view.Shell.RefreshAsync(session);
        await Interface.UntilAsync(() => reading.IsReached);
        pane.Hide(DiagramProbe.Find(pane.Canvas, Stores).Model.Item);
        await Interface.UntilAsync(() => pane.Canvas.Scene!.Boxes.Count == Before);
        reading.Open();
        await Interface.UntilAsync(() => pane.Graph!.Tables.Count > After && ReferenceEquals(pane.Canvas.Scene!.Graph, pane.Graph));
        await Assert.That(DiagramProbe.Titles(pane.Canvas)).IsEqualTo(Shown);
    });

    /// <summary>A table that is dragged while the tables are read and arranged again stays under the pointer and where it is dropped.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DraggedTablesStayDuringARefresh() => Interface.RunAsync(static async view =>
    {
        var (session, pane) = await OpenAsync(view);
        var reading = session.Hold(nameof(session.DatabaseModelAsync));
        await AddAccountsAsync(view, session);
        await Interface.UntilAsync(() => reading.IsReached);
        var box = DiagramProbe.Find(pane.Canvas, Orders);
        var drop = Drag(pane.Canvas, box);
        reading.Open();
        await Interface.UntilAsync(() => pane.Graph!.Tables.Count == After);
        drop();
        var place = box.Position;
        await Interface.UntilAsync(() => DiagramProbe.Titles(pane.Canvas) is All);
        await Assert.That(DiagramProbe.Find(pane.Canvas, Orders).Position).IsEqualTo(place);
    });

    /// <summary>A table that is dragged while the diagram is arranged again keeps its place, and the other tables do not return to their old ones.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DraggedTablesDoNotUndoAnArrangement() => Interface.RunAsync(static async view =>
    {
        var (_, pane) = await OpenAsync(view);
        var canvas = pane.Canvas;
        canvas.Select(DiagramProbe.Find(canvas, Orders));
        Interface.Press(view, PhysicalKey.ArrowRight, RawInputModifiers.Shift);
        Interface.Press(view, PhysicalKey.ArrowDown, RawInputModifiers.Shift);
        var orders = DiagramProbe.Find(canvas, Orders).Position;
        var box = DiagramProbe.Find(canvas, Customers);
        var drop = Drag(canvas, box);
        pane.Arrange();
        drop();
        var place = box.Position;
        await Interface.UntilAsync(() => !ReferenceEquals(DiagramProbe.Find(canvas, Customers), box));
        await Assert.That(DiagramProbe.Find(canvas, Customers).Position).IsEqualTo(place);
        await Assert.That(DiagramProbe.Find(canvas, Orders).Position).IsNotEqualTo(orders);
        await Assert.That(pane.Subject.Memory.PlaceOf(pane.Subject.Key, DiagramProbe.Find(canvas, Orders).Model.Item)).IsNull();
    });

    /// <summary>A table that the user selects while a searched one is being added stays selected. The keyboard alone selects nothing then.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LateResultsKeepTheSelection() => Interface.RunAsync(static async view =>
    {
        var (_, pane) = await OpenAsync(view);
        var canvas = pane.Canvas;
        foreach (var isSelecting in (bool[])[true, false])
        {
            pane.Hide(DiagramProbe.Find(canvas, Stores).Model.Item);
            await Interface.UntilAsync(() => canvas.Scene!.Boxes.Count == Before - 1);
            canvas.Select(null);
            var release = Press(canvas);
            Interface.Press(view, PhysicalKey.F, RawInputModifiers.Control);
            Interface.Type(view, Stores);
            Interface.Press(view, PhysicalKey.Enter);
            Interface.Press(view, PhysicalKey.F6);
            await Assert.That((canvas.IsFocused, canvas.Selected)).IsEqualTo((true, null));
            if (isSelecting)
            {
                Interface.Press(view, PhysicalKey.ArrowRight);
            }

            var selected = canvas.Selected?.Title ?? Stores;
            await Assert.That(selected is Stores).IsNotEqualTo(isSelecting);
            release();
            await Interface.UntilAsync(() => canvas.Scene!.Boxes.Count == Before);
            await Assert.That(canvas.Selected?.Title).IsEqualTo(selected);
        }
    });

    /// <summary>A diagram that is canceled after its tables were read, but before they are shown, stays canceled until it is read again.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CanceledDiagramsStayCanceled() => Interface.RunAsync(static async view =>
    {
        const string canceled = "The tables were not read.";
        using var arranging = new ManualResetEventSlim();
        var (session, pane, reading) = await OpenUnreadAsync(view);
        session.ColumnsRelease = arranging;
        var loading = pane.LoadAsync();
        reading.Open();
        await Interface.UntilAsync(() => pane.Graph is not null);
        Interface.Click(pane, "Cancel");
        arranging.Set();
        await loading;
        await Assert.That(pane.Canvas.Scene).IsNull();
        await Assert.That(DesignWindow.Texts(pane)).Contains(canceled);
        Interface.Click(pane, "Read again");
        await Interface.UntilAsync(() => pane.Canvas.Scene is not null);
        await Assert.That(DiagramProbe.Titles(pane.Canvas)).IsEqualTo("customers,orders,stores");
        await Assert.That(DesignWindow.Texts(pane)).DoesNotContain(canceled);
    });

    /// <summary>Commands that need the tables say so while these are read, and a table that is searched in that time is shown afterwards.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task EarlyRequestsAreAnswered() => Interface.RunAsync(static async view =>
    {
        var (_, pane, reading) = await OpenUnreadAsync(view);
        foreach (var request in (Action[])[() => Interface.Click(pane, "Tables…"), () => Interface.Click(pane, "Arrange"), () => _ = DiagramExport.SavePngAsync(pane)])
        {
            view.Shell.Work.Report(string.Empty);
            request();
            await Assert.That(view.Shell.Work.Latest.Value.Text).IsEqualTo("The diagram is not shown yet. Try again when its tables were read.");
        }

        await Assert.That(view.Shell.Dialogs.IsOpen).IsFalse();
        Interface.Press(view, PhysicalKey.F, RawInputModifiers.Control);
        Interface.Type(view, Stores);
        Interface.Press(view, PhysicalKey.Enter);
        reading.Open();
        await Interface.UntilAsync(() => pane.Canvas.Selected?.Title is Stores);
        await Assert.That(DesignWindow.Texts(pane)).Contains("stores, 1 of 1 table");
    });

    /// <summary>A diagram stays open when its selected table is renamed or deleted.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ChangedTablesKeepTheDiagram() => Interface.RunAsync(static async view =>
    {
        var (session, pane) = await OpenAsync(view);
        var page = view.Shell.Pages.Current;
        pane.Canvas.Select(DiagramProbe.Find(pane.Canvas, Orders));
        await DesignWindow.RunAsync(view, CommandIds.Rename, session, page!.Item);
        _ = await DesignWindow.DialogAsync(view);
        Interface.Type(view, "bills");
        await DesignWindow.AcceptAsync(view, "Rename");
        await Interface.ReportsAsync(view.Shell.Work, "Renamed orders to bills.");
        await Assert.That(view.Shell.Pages.Current).IsSameReferenceAs(page);
        await Interface.UntilAsync(() => DiagramProbe.Titles(pane.Canvas) is "bills,customers,stores");

        pane.Canvas.Select(DiagramProbe.Find(pane.Canvas, "bills"));
        await DesignWindow.RunAsync(view, CommandIds.Drop, session, page.Item);
        _ = await DesignWindow.DialogAsync(view);
        await DesignWindow.AcceptAsync(view, "Delete table");
        await Interface.ReportsAsync(view.Shell.Work, "Deleted bills.");
        await Assert.That(view.Shell.Pages.Current).IsSameReferenceAs(page);
        await Interface.UntilAsync(() => DiagramProbe.Titles(pane.Canvas) is "customers,stores");
    });

    /// <summary>A relation that is created after its diagram was closed does not read the tables again for it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ClosedDiagramsReadNothing() => Interface.RunAsync(static async view =>
    {
        var (session, pane) = await OpenAsync(view);
        var describing = session.Hold(nameof(session.DescribeAsync));
        var relating = RelationForm.ShowAsync(pane, new(DiagramProbe.Find(pane.Canvas, Customers), "id", DiagramProbe.Find(pane.Canvas, Stores), null));
        await Interface.UntilAsync(() => describing.IsReached);
        await Assert.That(await view.Shell.Pages.CloseAsync(view.Shell.Pages.Current!)).IsTrue();
        describing.Open();
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        var reading = session.Hold(nameof(session.DatabaseModelAsync));
        Interface.Click(view.Shell.Dialogs, "Create relation");
        await Interface.UntilAsync(() => relating.IsCompleted || reading.IsReached);
        await Assert.That((relating.IsCompletedSuccessfully, reading.IsReached)).IsEqualTo((true, false));
    });

    /// <summary>A read that nobody asked for leaves the diagram when it fails. The keyboard does not start the next one, but the page and the next change do.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FailuresLeaveTheDiagram() => Interface.RunAsync(static async view =>
    {
        var (session, pane) = await OpenAsync(view);
        var page = view.Shell.Pages.Current!;
        pane.FocusCanvas();
        pane.Canvas.Select(DiagramProbe.Find(pane.Canvas, Orders));
        var reading = session.Hold(nameof(session.DatabaseModelAsync));
        await AddAccountsAsync(view, session);
        await Interface.UntilAsync(() => reading.IsReached);
        view.Shell.Work.Report(string.Empty);
        reading.Fail(new InputException(Failure));
        await Interface.ReportsAsync(view.Shell.Work, Failure);
        await Assert.That(DesignWindow.Texts(pane)).DoesNotContain(Retry);
        await Assert.That((pane.Canvas.IsFocused, pane.Canvas.Selected?.Title)).IsEqualTo((true, Orders));

        reading = session.Hold(nameof(session.DatabaseModelAsync));
        Interface.Press(view, PhysicalKey.F, RawInputModifiers.Control);
        Interface.Press(view, PhysicalKey.Escape);
        await Assert.That((pane.Canvas.IsFocused, reading.IsReached)).IsEqualTo((true, false));
        page.Focus();
        await Interface.UntilAsync(() => reading.IsReached);
        reading.Open();
        await Interface.UntilAsync(() => DiagramProbe.Titles(pane.Canvas) is All);
        await Assert.That(pane.Canvas.Selected?.Title).IsEqualTo(Orders);
    });

    /// <summary>The diagram takes the keyboard from a button that disappears when its tables are shown.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DiagramTakesTheKeyboard() => Interface.RunAsync(static async view =>
    {
        var (session, pane, reading) = await OpenUnreadAsync(view);
        reading.Fail(new InputException(Failure));
        await Interface.UntilAsync(() => DesignWindow.Texts(pane).Contains(Retry, StringComparison.Ordinal));
        session.Hold(nameof(session.DatabaseModelAsync)).Open();
        await Assert.That(Button(pane, Retry).Focus()).IsTrue();
        Interface.Press(view, PhysicalKey.Enter);
        await Interface.UntilAsync(() => pane.Canvas.Scene is not null);
        await Assert.That(pane.Canvas.IsFocused).IsTrue();

        pane.Hide(DiagramProbe.Find(pane.Canvas, Stores).Model.Item);
        await Interface.UntilAsync(() => pane.Canvas.Scene!.Boxes.Count == Before - 1);
        await Assert.That(Button(pane, "Show all 3").Focus()).IsTrue();
        Interface.Press(view, PhysicalKey.Enter);
        await Interface.UntilAsync(() => pane.Canvas.Scene!.Boxes.Count == Before);
        await Assert.That(pane.Canvas.IsFocused).IsTrue();
    });

    /// <summary>The current result of a search is the same table after a new table has been found before it, and there is none when this table is gone.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SearchStaysAtItsTable() => Interface.RunAsync(static async view =>
    {
        const string text = "ers";
        var (session, pane) = await OpenAsync(view);
        Interface.Press(view, PhysicalKey.F, RawInputModifiers.Control);
        Interface.Type(view, text);
        Interface.Press(view, PhysicalKey.Enter);
        await Interface.UntilAsync(() => pane.Canvas.Selected?.Title is Customers);
        await Assert.That(DesignWindow.Texts(pane)).Contains("customers, 1 of 2 tables");
        await ChangeAsync(view, session, "CREATE TABLE buyers (id INTEGER PRIMARY KEY)");
        await Interface.UntilAsync(() => DiagramProbe.Titles(pane.Canvas) is "buyers,customers,orders,stores");
        await Assert.That((pane.Canvas.Selected?.Title, DesignWindow.Texts(pane).Contains("customers, 2 of 3 tables", StringComparison.Ordinal))).IsEqualTo((Customers, true));

        await ChangeAsync(view, session, "DROP TABLE orders; DROP TABLE customers");
        await Interface.UntilAsync(() => DiagramProbe.Titles(pane.Canvas) is "buyers,stores");
        await Assert.That(DesignWindow.Texts(pane)).Contains("1 found");
    });

    /// <summary>Opens the diagram of a source whose requests can be stopped.</summary>
    /// <param name="view">Main view.</param>
    /// <returns>The source and its diagram.</returns>
    private static async Task<(HeldSession Session, DiagramPane Pane)> OpenAsync(MainView view)
    {
        var session = await DesignWindow.OpenHeldAsync(view, Script);
        return (session, await DiagramProbe.OpenAsync(view));
    }

    /// <summary>Opens a diagram whose tables are not read before the test allows it.</summary>
    /// <param name="view">Main view.</param>
    /// <returns>The source, its diagram and what stops its tables.</returns>
    private static async Task<(HeldSession Session, DiagramPane Pane, RequestGate Reading)> OpenUnreadAsync(MainView view)
    {
        var session = await DesignWindow.OpenHeldAsync(view, Script);
        var reading = session.Hold(nameof(session.DatabaseModelAsync));
        await view.Shell.Commands.RunAsync(ModelFeature.ShowDiagram, new(view.Shell, session));
        await Interface.UntilAsync(() => reading.IsReached);
        return (session, Interface.Find<DiagramPane>(view), reading);
    }

    /// <summary>Creates a table that comes before all others, and lets the application follow.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="session">Source.</param>
    /// <returns>Completion of the change. The diagram is still read then.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task AddAccountsAsync(MainView view, HeldSession session) => ChangeAsync(view, session, Accounts);

    /// <summary>Changes the source and lets the application follow.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="session">Source.</param>
    /// <param name="sql">Statements.</param>
    /// <returns>Completion of the change. The diagram is still read then.</returns>
    private static async Task ChangeAsync(MainView view, HeldSession session, string sql)
    {
        _ = await session.ExecuteAsync(sql, CancellationToken.None);
        await view.Shell.RefreshAsync(session);
    }

    /// <summary>Finds a button.</summary>
    /// <param name="pane">Diagram.</param>
    /// <param name="name">Text.</param>
    /// <returns>The button.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Button Button(DiagramPane pane, string name) => Interface.Find<Button>(pane, button => Interface.NameOf(button) == name);

    /// <summary>Drags a table and keeps the button pressed.</summary>
    /// <param name="canvas">Diagram.</param>
    /// <param name="box">Table.</param>
    /// <returns>Moves the table a second time and releases the button.</returns>
    private static Action Drag(DiagramCanvas canvas, DiagramBox box)
    {
        var window = TopLevel.GetTopLevel(canvas)!;
        var start = canvas.TranslatePoint(canvas.ToView(box.RowBounds(DiagramBox.TitleRow).Center), window)!.Value;
        window.MouseDown(start, MouseButton.Left);
        window.MouseMove(start + Start, RawInputModifiers.LeftMouseButton);
        return () =>
        {
            window.MouseMove(start + Movement, RawInputModifiers.LeftMouseButton);
            window.MouseUp(start + Movement, MouseButton.Left);
        };
    }

    /// <summary>Holds the middle button over the diagram, so that no arranged tables are shown.</summary>
    /// <param name="canvas">Diagram.</param>
    /// <returns>Releases the button.</returns>
    private static Action Press(DiagramCanvas canvas)
    {
        var window = TopLevel.GetTopLevel(canvas)!;
        var place = canvas.TranslatePoint(Start, window)!.Value;
        window.MouseDown(place, MouseButton.Middle);
        return () => window.MouseUp(place, MouseButton.Middle);
    }

    /// <summary>Chooses an entry of a menu.</summary>
    /// <param name="menu">Entries.</param>
    /// <param name="text">Text of the entry.</param>
    private static void Choose(IReadOnlyList<Control> menu, string text)
    {
        foreach (var entry in menu)
        {
            if (entry is MenuItem { Header: string header } && header == text)
            {
                entry.RaiseEvent(new(MenuItem.ClickEvent));
            }
        }
    }
}
