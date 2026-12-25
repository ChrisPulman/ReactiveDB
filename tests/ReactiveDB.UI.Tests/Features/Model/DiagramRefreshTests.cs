// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using ReactiveDB.UI.Features.Model;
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

    /// <summary>Opens the diagram of a source whose requests can be stopped.</summary>
    /// <param name="view">Main view.</param>
    /// <returns>The source and its diagram.</returns>
    private static async Task<(HeldSession Session, DiagramPane Pane)> OpenAsync(MainView view)
    {
        var session = await DesignWindow.OpenHeldAsync(view, Script);
        return (session, await DiagramProbe.OpenAsync(view));
    }

    /// <summary>Creates a table that comes before all others, and lets the application follow.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="session">Source.</param>
    /// <returns>Completion of the change. The diagram is still read then.</returns>
    private static async Task AddAccountsAsync(MainView view, HeldSession session)
    {
        _ = await session.ExecuteAsync(Accounts, CancellationToken.None);
        await view.Shell.RefreshAsync(session);
    }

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
