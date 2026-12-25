// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Input;
using Avalonia.VisualTree;
using ReactiveDB.UI.Features.Sources;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Views;

/// <summary>Checks the layout at small and large window sizes in both themes with the real font.</summary>
public sealed class LayoutTests
{
    /// <summary>Width below which the explorer covers the pages.</summary>
    private const double CompactWidth = 800;

    /// <summary>Query that produces rows.</summary>
    private const string Query = "SELECT * FROM customers";

    /// <summary>The start page, an editor with a result, the explorer and every dialog fit into the window.</summary>
    /// <param name="width">Window width.</param>
    /// <param name="height">Window height.</param>
    /// <param name="theme">Theme.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(640, 420, "Light")]
    [Arguments(640, 420, "Dark")]
    [Arguments(1024, 700, "Light")]
    [Arguments(1024, 700, "Dark")]
    [Arguments(1280, 860, "Light")]
    [Arguments(1280, 860, "Dark")]
    [Arguments(1920, 1080, "Light")]
    [Arguments(1920, 1080, "Dark")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task EverythingFits(int width, int height, string theme) => Interface.RunAsync(
        settings => settings with { Theme = Enum.Parse<ThemeChoice>(theme) },
        async (_, view) =>
        {
            Interface.Resize(view, width, height);
            await Assert.That(view.Bounds.Width).IsEqualTo(width);
            await CheckAsync(view, "start page");
            var shell = view.Shell;
            await shell.Commands.RunAsync(CommandIds.Sample);
            await Interface.UntilAsync(() => shell.Explorer.Nodes.Count > 1);
            await CheckAsync(view, "start page with a source");
            shell.OpenEditor!(shell.Sources.Items[0], Query, null);
            var query = Interface.Find<QueryView>(view);
            Interface.Press(view, PhysicalKey.F5);
            await Interface.UntilAsync(() => !query.Bar.IsRunning && query.Current is { Phase.Value: RunPhase.Completed });
            await CheckAsync(view, "editor with rows");
            await Assert.That(shell.Explorer.IsEffectivelyVisible).IsEqualTo(width >= CompactWidth);
            Interface.Press(view, PhysicalKey.B, RawInputModifiers.Control);
            await Assert.That(shell.Explorer.IsEffectivelyVisible).IsEqualTo(width < CompactWidth);
            await CheckAsync(view, "other explorer state");
            Interface.Press(view, PhysicalKey.B, RawInputModifiers.Control);
            await CheckDialogAsync(view, "settings", shell.Commands.RunAsync(CommandIds.Settings));
            await CheckDialogAsync(view, "shortcuts", shell.Commands.RunAsync("shortcuts"));
            await CheckDialogAsync(view, "palette", shell.Commands.RunAsync(CommandIds.Palette));
            await CheckDialogAsync(view, "connect", ConnectDialog.ShowAsync(shell, null));
            var question = shell.Dialogs.ConfirmAsync("Drop customers?", "This removes the table and its 400 rows for good.", "Drop table", true, "customers");
            await CheckDialogAsync(view, "confirmation", question);
        });

    /// <summary>Checks an open dialog and closes it with Escape.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="name">Name for a failure.</param>
    /// <param name="closed">Completion of the dialog.</param>
    /// <returns>Completion of the check.</returns>
    private static async Task CheckDialogAsync(MainView view, string name, Task closed)
    {
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        var layer = Interface.Find<DialogLayer>(view);
        await Assert.That(string.Join('\n', LayoutCheck.Problems(layer))).IsEmpty().Because(name);
        await Assert.That(layer.IsVisualAncestorOf(Interface.Focused(view)!)).IsTrue().Because(name);
        Interface.Press(view, PhysicalKey.Escape);
        await closed;
        await Assert.That(view.Shell.Dialogs.IsOpen).IsFalse();
    }

    /// <summary>Checks the visible part of the main view.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="name">Name for a failure.</param>
    /// <returns>Completion of the check.</returns>
    private static async Task CheckAsync(MainView view, string name)
    {
        // The explorer of a narrow window covers the page on purpose.
        var explorer = view.Shell.Explorer;
        Avalonia.Controls.Control root = explorer.IsEffectivelyVisible && view.Bounds.Width < CompactWidth ? explorer : view;
        await Assert.That(string.Join('\n', LayoutCheck.Problems(root))).IsEmpty().Because(name);
    }
}
