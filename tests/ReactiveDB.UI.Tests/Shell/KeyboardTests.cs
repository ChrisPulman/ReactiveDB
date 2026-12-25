// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Code;

namespace ReactiveDB.UI.Tests.Shell;

/// <summary>Checks that everything can be reached with keys alone, starting without any focus.</summary>
public sealed class KeyboardTests
{
    /// <summary>Tab stops before the checks give up.</summary>
    private const int ManySteps = 80;

    /// <summary>Moves between areas, which return to the first one.</summary>
    private const int AreaSteps = 4;

    /// <summary>Sources offered for a command.</summary>
    private const int OfferedSources = 2;

    /// <summary>Table of the sample database.</summary>
    private const string Table = "order_lines";

    /// <summary>The first Tab stop of a new window is New.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FirstTabStopIsNew() => Interface.RunAsync(static async view =>
    {
        await Assert.That(Interface.Focused(view)).IsNull();
        Interface.Press(view, PhysicalKey.Tab);
        await Assert.That((Interface.Focused(view) as Button)?.Content as string).IsEqualTo("New");
    });

    /// <summary>Tab reaches the search box, the start page and the settings, and returns to the beginning.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TabReachesEveryArea() => Interface.RunAsync(static async view =>
    {
        var names = new HashSet<string>();
        for (var step = 0; step < ManySteps; step++)
        {
            Interface.Press(view, PhysicalKey.Tab);
            if (Interface.Focused(view) is { } focused)
            {
                _ = names.Add(Avalonia.Automation.AutomationProperties.GetName(focused) ?? (focused as ContentControl)?.Content as string ?? focused.GetType().Name);
            }
        }

        await Assert.That(names).Contains("New");
        await Assert.That(names).Contains("Search tables and columns");
        await Assert.That(names).Contains("Try sample data");
        await Assert.That(names).Contains("Preferences");
    });

    /// <summary>A source that finishes opening leaves the keyboard in a dialog that was opened in the meantime.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DialogKeepsKeyboard() => Interface.RunAsync(static async view =>
    {
        await view.Shell.Commands.RunAsync(CommandIds.Sample);
        Interface.Press(view, PhysicalKey.P, RawInputModifiers.Control | RawInputModifiers.Shift);
        await Assert.That(FocusFinder.IsWithin(view.Shell.Dialogs)).IsTrue();
        view.Shell.ShowExplorer!();
        await Assert.That(FocusFinder.IsWithin(view.Shell.Dialogs)).IsTrue();
        Interface.Press(view, PhysicalKey.Escape);
        await Interface.UntilAsync(() => !view.Shell.Dialogs.IsOpen);
        view.Shell.ShowExplorer!();
        await Assert.That(FocusFinder.IsWithin(view.Shell.Explorer)).IsTrue();
    });

    /// <summary>A command that needs a source explains it when none is open.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CommandWithoutSourceExplains() => Interface.RunAsync(static async view =>
    {
        Interface.Press(view, PhysicalKey.N, RawInputModifiers.Control);
        await Assert.That(view.Shell.Work.Latest.Value.Text).Contains("Open a database or data file first");
        await Assert.That(view.Shell.Pages.Items).IsEmpty();
    });

    /// <summary>A command that needs a source asks which one when several are open.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CommandAsksForSource() => Interface.RunAsync(static async view =>
    {
        var shell = view.Shell;
        IDataSession? used = null;
        shell.Commands.Register(new AppCommand("count", "Count", CommandGroup.Maintain, Use) { NeedsSource = true, Accepts = static session => session.Name != "third" });
        foreach (var name in (string[])["first", "second", "third"])
        {
            await shell.Sources.AddAsync(new FakeSession(name), null);
        }

        shell.Explorer.List.SelectedItem = null;
        var counted = shell.Commands.RunAsync("count");
        await Interface.UntilAsync(() => shell.Dialogs.IsOpen);
        var picker = Interface.Find<PaletteView>(view);
        await Assert.That(picker.Shown.Count).IsEqualTo(OfferedSources);
        Interface.Type(view, "sec");
        Interface.Press(view, PhysicalKey.Enter);
        await counted;
        await Assert.That(used!.Name).IsEqualTo("second");

        void Use(CommandTarget target) => used = target.Source;
    });

    /// <summary>F6 and Shift+F6 move between the explorer, the page and its results.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task AreasFollowEachOther() => Interface.RunAsync(static async view =>
    {
        var shell = view.Shell;
        await shell.Commands.RunAsync("new-memory");
        Interface.Press(view, PhysicalKey.N, RawInputModifiers.Control);
        var query = Interface.Find<QueryView>(view);
        query.Sql = "SELECT 1 AS one";
        Interface.Press(view, PhysicalKey.F5);
        await Interface.UntilAsync(() => !query.Bar.IsRunning && query.Current is { Phase.Value: ReactiveDB.UI.State.RunPhase.Completed });
        var areas = new List<string>();
        for (var step = 0; step < AreaSteps; step++)
        {
            Interface.Press(view, PhysicalKey.F6);
            areas.Add(Area());
        }

        await Assert.That(string.Join(' ', areas)).IsEqualTo("results explorer editor results");
        Interface.Press(view, PhysicalKey.F6, RawInputModifiers.Shift);
        await Assert.That(Area()).IsEqualTo("editor");

        string Area()
        {
            var focused = Interface.Focused(view)!;
            if (Avalonia.VisualTree.VisualExtensions.IsVisualAncestorOf(shell.Explorer, focused))
            {
                return "explorer";
            }

            return focused is CodeEditor ? "editor" : "results";
        }
    });

    /// <summary>The page receives its own shortcuts before the application, even when nothing has the keyboard.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task PageHandlesItsShortcuts() => Interface.RunAsync(static async view =>
    {
        var page = view.Shell.Pages.Open("page", static () => new FakePage("page"));
        Interface.ClearFocus(view);
        Interface.Press(view, PhysicalKey.F5);
        await Assert.That(page.Keys).Contains(Key.F5);
    });

    /// <summary>The palette finds commands, tables and pages, and runs the choice.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task PaletteRunsCommandsAndOpensTables() => Interface.RunAsync(static async view =>
    {
        var shell = view.Shell;
        await shell.Commands.RunAsync(CommandIds.Sample);
        await Interface.UntilAsync(() => shell.Explorer.Nodes.Count > 1);
        Interface.Press(view, PhysicalKey.P, RawInputModifiers.Control | RawInputModifiers.Shift);
        await Interface.UntilAsync(() => shell.Dialogs.IsOpen);
        Interface.Type(view, "new query");
        await Assert.That(Interface.Find<PaletteView>(view).Shown[0].Keys).IsEqualTo(Gestures.Text(new(Key.N, KeyModifiers.Control)));
        Interface.Press(view, PhysicalKey.Enter);
        await Interface.UntilAsync(() => shell.Pages.Items.Count == 1);
        await Assert.That(shell.Dialogs.IsOpen).IsFalse();
        Interface.Press(view, PhysicalKey.P, RawInputModifiers.Control | RawInputModifiers.Shift);
        Interface.Type(view, Table);
        await Interface.UntilAsync(() => Interface.Find<PaletteView>(view).Shown is [{ Title: Table }, ..]);
        Interface.Press(view, PhysicalKey.Enter);
        await Interface.UntilAsync(() => shell.Pages.Items.Count != 1);
        await Assert.That(shell.Pages.Current!.Title.Value.Text).IsEqualTo(Table);
        Interface.Press(view, PhysicalKey.F1);
        await Interface.UntilAsync(() => shell.Dialogs.IsOpen);
        var shortcut = Interface.Find<TextBlock>(shell.Dialogs, static text => text.Text == Gestures.Text(new(Key.P, KeyModifiers.Control | KeyModifiers.Shift)));
        await Assert.That(shortcut.IsEffectivelyVisible).IsTrue();
        Interface.Press(view, PhysicalKey.Escape);
    });

    /// <summary>On the page of a table, saving without changes does not ask for an editor, and commands for the whole source name the source instead of the table.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TablePagesNameTheirTarget() => Interface.RunAsync(static async view =>
    {
        var shell = view.Shell;
        await shell.Commands.RunAsync(CommandIds.Sample);
        var session = shell.Sources.Items[0];
        await shell.OpenAsync(session, new(CatalogKind.Table, Table));
        await Interface.UntilAsync(() => shell.Target.Relation is not null);
        Interface.Press(view, PhysicalKey.S, RawInputModifiers.Control);
        await Interface.UntilAsync(() => shell.Work.Latest.Value.Text == "Change a row first.");
        var entries = shell.Commands.Entries(shell.Target);
        await Assert.That(entries.Find(static entry => entry.Title == "Copy tables to…")!.Detail).IsEqualTo(session.Name);
        await Assert.That(entries.Exists(static entry => entry.Detail == Table)).IsTrue();
    });

    /// <summary>Every command has a name of its own, a unique identifier and a shortcut that no other command uses.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CommandsAreDistinct() => Interface.RunAsync(static async view =>
    {
        var used = new HashSet<string>();
        foreach (var command in view.Shell.Commands.All)
        {
            await Assert.That(used.Add($"id {command.Id}")).IsTrue().Because(command.Id);
            await Assert.That(used.Add($"title {command.Title}")).IsTrue().Because(command.Title);
            await Assert.That(command.Gesture is null || used.Add($"{command.Gesture}")).IsTrue().Because(command.Keys);
            await Assert.That(command.OtherGesture is null || used.Add($"{command.OtherGesture}")).IsTrue().Because(command.Keys);
        }
    });
}
