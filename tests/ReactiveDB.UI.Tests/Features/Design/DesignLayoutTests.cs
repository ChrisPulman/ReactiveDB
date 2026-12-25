// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Design;

namespace ReactiveDB.UI.Tests.Features.Design;

/// <summary>Checks that every page and dialog of the designer fits into the window.</summary>
public sealed class DesignLayoutTests
{
    /// <summary>Table with a long name and every kind of part.</summary>
    private const string Orders = "customer_orders_of_the_previous_year";

    /// <summary>Tables, views, sequences and functions.</summary>
    private const string Script = $"""
        CREATE TABLE customers(id INTEGER PRIMARY KEY, name VARCHAR(80) NOT NULL UNIQUE);
        CREATE TABLE {Orders}(id INTEGER PRIMARY KEY, a_column_with_a_very_long_name_that_needs_much_room DECIMAL(12,2) DEFAULT 0,
            customer_id INTEGER REFERENCES customers(id), CHECK (a_column_with_a_very_long_name_that_needs_much_room >= 0));
        CREATE INDEX orders_customer ON {Orders}(customer_id);
        CREATE VIEW recent AS SELECT id, a_column_with_a_very_long_name_that_needs_much_room FROM {Orders};
        CREATE SEQUENCE numbers;
        CREATE MACRO with_tax(amount, rate) AS amount * (1 + rate);
        """;

    /// <summary>Verifies pages and dialogs in one window size and theme.</summary>
    /// <param name="width">Window width.</param>
    /// <param name="height">Window height.</param>
    /// <param name="theme">Theme.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments(640, 420, "Light")]
    [Arguments(640, 420, "Dark")]
    [Arguments(1024, 700, "Light")]
    [Arguments(1280, 860, "Dark")]
    [Arguments(1920, 1080, "Light")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task EverythingFits(int width, int height, string theme) => Interface.RunAsync(
        settings => settings with { Theme = Enum.Parse<ThemeChoice>(theme) },
        (_, view) =>
        {
            Interface.Resize(view, width, height);
            return CheckAllAsync(view);
        });

    /// <summary>Checks every page and dialog.</summary>
    /// <param name="view">Window content.</param>
    /// <returns>Completion of the checks.</returns>
    private static async Task CheckAllAsync(MainView view)
    {
        var session = await DesignWindow.OpenAsync(view, Script);
        var archive = new NativeSession(NativeStore.CreateMemory(null), "archive", "archive");
        _ = await archive.ExecuteAsync("CREATE TABLE customers(id INTEGER PRIMARY KEY)", CancellationToken.None);
        await view.Shell.Sources.AddAsync(archive, null);
        var orders = Item(CatalogKind.Table, Orders);
        _ = await DesignWindow.OpenStructureAsync(view, session, Orders);
        await CheckAsync(view, "structure");
        _ = view.Shell.OpenTable(session, orders, SectionIds.Definition);
        await CheckPageAsync<TextBox>(view, "definition");
        await OpenAsync(view, session, "new-table", null);
        await CheckPageAsync<TableDesigner>(view, "new table");
        await OpenAsync(view, session, "open-entry", Item(CatalogKind.Sequence, "numbers"));
        await CheckPageAsync<ObjectView>(view, "sequence");
        await OpenAsync(view, session, "open-entry", Item(CatalogKind.Routine, "with_tax"));
        await CheckPageAsync<ObjectView>(view, "function");
        foreach (var command in (string[])["new-view", "new-sequence", "new-function", "new-schema", "new-table-query", "word-search-index"])
        {
            await CheckDialogAsync(view, session, command, orders);
        }

        foreach (var command in (string[])["new-index", "delete-rows", "compare-structure", CommandIds.Rename, CommandIds.Drop])
        {
            await CheckDialogAsync(view, session, command, orders);
        }

        await OpenAsync(view, session, "compare-structure", null);
        _ = await DesignWindow.DialogAsync(view);
        await DesignWindow.AcceptAsync(view, "Compare");
        await CheckPageAsync<DifferenceList>(view, "comparison");
    }

    /// <summary>Names an entry of the main schema.</summary>
    /// <param name="kind">Kind.</param>
    /// <param name="name">Name.</param>
    /// <returns>The entry.</returns>
    private static CatalogItem Item(CatalogKind kind, string name) => new(kind, name, DesignWindow.Schema);

    /// <summary>Runs a command.</summary>
    /// <param name="view">Window content.</param>
    /// <param name="session">Source.</param>
    /// <param name="command">Command.</param>
    /// <param name="item">Selected entry, or null.</param>
    /// <returns>Completion of the start.</returns>
    private static async Task OpenAsync(MainView view, NativeSession session, string command, CatalogItem? item)
    {
        var place = command == "word-search-index" ? Item(CatalogKind.Table, "customers") : item;
        await DesignWindow.RunAsync(view, command, session, place);
    }

    /// <summary>Checks a dialog, moves the keyboard through it and closes it.</summary>
    /// <param name="view">Window content.</param>
    /// <param name="session">Source.</param>
    /// <param name="command">Command that opens the dialog.</param>
    /// <param name="item">Selected entry.</param>
    /// <returns>Completion of the check.</returns>
    private static async Task CheckDialogAsync(MainView view, NativeSession session, string command, CatalogItem item)
    {
        await OpenAsync(view, session, command, item);
        var layer = await DesignWindow.DialogAsync(view);
        await Assert.That(layer.IsVisualAncestorOf(Interface.Focused(view)!)).IsTrue().Because(command);
        Interface.Press(view, PhysicalKey.Escape);
        await Interface.UntilAsync(() => !view.Shell.Dialogs.IsOpen);
    }

    /// <summary>Waits for the content of the current page and checks it.</summary>
    /// <typeparam name="T">Main control of the page.</typeparam>
    /// <param name="view">Window content.</param>
    /// <param name="name">Name for a failure.</param>
    /// <returns>Completion of the check.</returns>
    private static async Task CheckPageAsync<T>(MainView view, string name)
        where T : Control
    {
        await Interface.UntilAsync(() => view.Shell.Pages.Current is { } current && IsShown<T>(current.View));
        await CheckAsync(view, name);
    }

    /// <summary>Reports whether a page shows a control. Other sections of the page keep theirs hidden.</summary>
    /// <typeparam name="T">Control.</typeparam>
    /// <param name="page">Page.</param>
    /// <returns>Whether it is visible.</returns>
    private static bool IsShown<T>(Control page)
        where T : Control
    {
        foreach (var visual in page.GetVisualDescendants())
        {
            if (visual is T { IsEffectivelyVisible: true })
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Checks the current page.</summary>
    /// <param name="view">Window content.</param>
    /// <param name="name">Name for a failure.</param>
    /// <returns>Completion of the check.</returns>
    private static async Task CheckAsync(MainView view, string name) =>
        await Assert.That(string.Join('\n', LayoutCheck.Problems(view.Shell.Pages.Current!.View))).IsEmpty().Because(name);
}
