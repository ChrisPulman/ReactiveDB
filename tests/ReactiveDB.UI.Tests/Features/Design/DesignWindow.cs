// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.VisualTree;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Design;

namespace ReactiveDB.UI.Tests.Features.Design;

/// <summary>Opens tables in the real window.</summary>
internal static class DesignWindow
{
    /// <summary>Schema of ReactiveDB tables.</summary>
    internal const string Schema = "main";

    /// <summary>Opens a database in memory.</summary>
    /// <param name="view">Window content.</param>
    /// <param name="script">Statements that fill it.</param>
    /// <returns>The session.</returns>
    internal static async Task<NativeSession> OpenAsync(MainView view, string script)
    {
        var session = await CreateAsync("memory", script);
        await AddAsync(view, session);
        return session;
    }

    /// <summary>Opens a database in memory whose requests can be stopped.</summary>
    /// <param name="view">Window content.</param>
    /// <param name="script">Statements that fill it.</param>
    /// <param name="name">Name of the source.</param>
    /// <returns>The session.</returns>
    internal static async Task<HeldSession> OpenHeldAsync(MainView view, string script, string name = "memory")
    {
        var session = new HeldSession(await CreateAsync(name, script));
        await AddAsync(view, session);
        return session;
    }

    /// <summary>Creates a database in memory.</summary>
    /// <param name="name">Name of the source.</param>
    /// <param name="script">Statements that fill it.</param>
    /// <returns>The session.</returns>
    internal static async Task<NativeSession> CreateAsync(string name, string script)
    {
        var session = new NativeSession(NativeStore.CreateMemory(null), name, name);
        if (script.Length != 0)
        {
            _ = await session.ExecuteAsync(script, CancellationToken.None);
        }

        return session;
    }

    /// <summary>Adds a source to the window.</summary>
    /// <param name="view">Window content.</param>
    /// <param name="session">Source.</param>
    /// <returns>Completion of the first listing.</returns>
    internal static async Task AddAsync(MainView view, IDataSession session)
    {
        await view.Shell.Sources.AddAsync(session, null);
        await Interface.UntilAsync(() => view.Shell.Explorer.Nodes.Count != 0);
    }

    /// <summary>Opens the structure of a table.</summary>
    /// <param name="view">Window content.</param>
    /// <param name="session">Source.</param>
    /// <param name="table">Table name.</param>
    /// <param name="schema">Schema.</param>
    /// <returns>The designer.</returns>
    internal static async Task<TableDesigner> OpenStructureAsync(MainView view, IDataSession session, string table, string? schema = Schema)
    {
        var page = view.Shell.OpenTable(session, new(CatalogKind.Table, table, schema), SectionIds.Structure)!;
        await Interface.UntilAsync(() => page.View.FindDescendantOfType<TableDesigner>() is not null);
        return page.View.FindDescendantOfType<TableDesigner>()!;
    }

    /// <summary>Runs a command without waiting for its dialogs.</summary>
    /// <param name="view">Window content.</param>
    /// <param name="command">Command.</param>
    /// <param name="session">Source.</param>
    /// <param name="item">Selected entry, or null.</param>
    /// <returns>Completion of the check that the command applies.</returns>
    internal static async Task RunAsync(MainView view, string command, IDataSession session, CatalogItem? item)
    {
        var target = new CommandTarget(view.Shell, session, item);
        await Assert.That(view.Shell.Commands.Find(command)!.IsReady(target)).IsTrue();
        _ = view.Shell.Commands.RunAsync(command, target);
    }

    /// <summary>Waits for the designer of the current page.</summary>
    /// <param name="view">Window content.</param>
    /// <returns>The designer.</returns>
    internal static async Task<TableDesigner> DesignerAsync(MainView view)
    {
        await Interface.UntilAsync(() => view.Shell.Pages.Current?.View.FindDescendantOfType<TableDesigner>() is not null);
        return view.Shell.Pages.Current!.View.FindDescendantOfType<TableDesigner>()!;
    }

    /// <summary>Gets the accessible name of the control with the keyboard focus.</summary>
    /// <param name="view">Window content.</param>
    /// <returns>The name, or null.</returns>
    internal static string? Focused(MainView view) => Interface.Focused(view) is { } focused ? Avalonia.Automation.AutomationProperties.GetName(focused) : null;

    /// <summary>Waits for a dialog and checks that it fits.</summary>
    /// <param name="view">Window content.</param>
    /// <returns>The dialog.</returns>
    internal static async Task<DialogLayer> DialogAsync(MainView view)
    {
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        var layer = Interface.Find<DialogLayer>(view);
        await Assert.That(string.Join('\n', LayoutCheck.Problems(layer))).IsEmpty();
        return layer;
    }

    /// <summary>Presses a button of the open dialog and waits until the dialog closes.</summary>
    /// <param name="view">Window content.</param>
    /// <param name="button">Text of the button.</param>
    /// <returns>Completion of the action.</returns>
    internal static async Task AcceptAsync(MainView view, string button)
    {
        var layer = Interface.Find<DialogLayer>(view);
        await Interface.ClickWhenReadyAsync(layer, button);
        await Interface.UntilAsync(() => !layer.IsAttachedToVisualTree() || HasFailure(layer));
        await Assert.That(Text(layer)).IsEmpty();
        await Interface.UntilAsync(() => view.Shell.Work.Items.Value.Count == 0);
    }

    /// <summary>Gets every visible text.</summary>
    /// <param name="root">Part of the window.</param>
    /// <returns>The texts, one for each line.</returns>
    internal static string Texts(Control root)
    {
        root.UpdateLayout();
        var texts = new List<string>();
        foreach (var visual in root.GetVisualDescendants())
        {
            if (visual is TextBlock { IsEffectivelyVisible: true, Text: { Length: > 0 } text })
            {
                texts.Add(text);
            }
        }

        return string.Join('\n', texts);
    }

    /// <summary>Reads a table.</summary>
    /// <param name="session">Source.</param>
    /// <param name="table">Table name.</param>
    /// <param name="schema">Schema.</param>
    /// <returns>The definition.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static ValueTask<TableModel> DescribeAsync(IDataSession session, string table, string? schema = Schema) =>
        session.DescribeAsync(new(CatalogKind.Table, table, schema), CancellationToken.None);

    /// <summary>Joins the column names of a table.</summary>
    /// <param name="table">Table.</param>
    /// <returns>The names.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Columns(TableModel table) => SqlList.Join(table.Columns, static column => column.Name);

    /// <summary>Gets the texts of an open dialog.</summary>
    /// <param name="layer">Dialog.</param>
    /// <returns>The texts, or an empty text when the dialog closed.</returns>
    private static string Text(DialogLayer layer) => layer.IsAttachedToVisualTree() ? Texts(layer) : string.Empty;

    /// <summary>Reports whether a dialog shows an error.</summary>
    /// <param name="layer">Dialog.</param>
    /// <returns>Whether an error is visible.</returns>
    private static bool HasFailure(DialogLayer layer)
    {
        foreach (var visual in layer.GetVisualDescendants())
        {
            if (visual is SelectableTextBlock { IsEffectivelyVisible: true, Text.Length: > 0 } text
                && Avalonia.Automation.AutomationProperties.GetLiveSetting(text) is Avalonia.Automation.AutomationLiveSetting.Assertive)
            {
                return true;
            }
        }

        return false;
    }
}
