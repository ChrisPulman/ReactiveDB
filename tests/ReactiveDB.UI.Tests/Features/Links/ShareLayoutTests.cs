// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Input;
using Avalonia.VisualTree;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Links;

namespace ReactiveDB.UI.Tests.Features.Links;

/// <summary>Checks that the parts of sharing fit into every window size in both themes.</summary>
public sealed class ShareLayoutTests
{
    /// <summary>The section, every form and the page of a shared query fit into the window.</summary>
    /// <param name="width">Window width.</param>
    /// <param name="height">Window height.</param>
    /// <param name="theme">Theme.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(640, 420, "Light")]
    [Arguments(640, 420, "Dark")]
    [Arguments(1024, 700, "Dark")]
    [Arguments(1280, 860, "Light")]
    [Arguments(1920, 1080, "Dark")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task EverythingFits(int width, int height, string theme) => Interface.RunAsync(
        settings => settings with { Theme = Enum.Parse<ThemeChoice>(theme) },
        async (_, view) =>
        {
            using var directory = new TemporaryDirectory();
            var path = directory.File("ada.rdblink");
            Interface.Resize(view, width, height);
            var window = new LinkWindow(view);
            var shop = await window.AddShopAsync();
            await CheckDialogAsync(view, "set up", window.Shell.Commands.RunAsync("share", new(window.Shell, shop)));
            await CheckAsync(view, "not shared");
            await window.ShareAsync(shop);
            await CheckAsync(view, "clients");
            await CheckDialogAsync(view, "Invite someone…");
            await CheckDialogAsync(view, "Add by certificate…");
            await CheckDialogAsync(view, "Settings…");
            window.Go(ShareView.OperationsTab);
            await CheckAsync(view, "operations");
            await CheckDialogAsync(view, "Add operation…");
            await CheckDialogAsync(view, "Change…");
            await CheckDialogAsync(view, "Test");
            await CheckDialogAsync(view, "Remove…");
            window.Go(ShareView.ActivityTab + 1);
            await CheckAsync(view, "certificates");
            await CheckDialogAsync(view, "Renew or replace…");
            await CheckDialogAsync(view, "Export…");
            await CheckDialogAsync(view, "connect", window.Shell.Commands.RunAsync("connect-shared"));
            var remote = await window.ConnectAsync(path, await window.InviteAsync(path));
            await window.RunAsync(remote, LinkWindow.Operation);
            await window.UntilStatusAsync("3 rows");
            await CheckAsync(view, "rows of an operation");
        });

    /// <summary>Opens a dialog with a button of the section and checks it.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="button">Text of the button.</param>
    /// <returns>Completion of the check.</returns>
    private static async Task CheckDialogAsync(MainView view, string button)
    {
        await LinkWindow.UntilShownAsync(button, view);
        Interface.Click(view, button);
        await CheckDialogAsync(view, button, Task.CompletedTask);
    }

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
        await Interface.UntilAsync(() => Interface.Focused(view) is { } focused && layer.IsVisualAncestorOf(focused));
        Interface.Press(view, PhysicalKey.Escape);
        await closed;
        await Interface.UntilAsync(() => !view.Shell.Dialogs.IsOpen);
    }

    /// <summary>Checks the current page.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="name">Name for a failure.</param>
    /// <returns>Completion of the check.</returns>
    private static async Task CheckAsync(MainView view, string name) =>
        await Assert.That(string.Join('\n', LayoutCheck.Problems(view.Shell.Pages.Current!.View))).IsEmpty().Because(name);
}
