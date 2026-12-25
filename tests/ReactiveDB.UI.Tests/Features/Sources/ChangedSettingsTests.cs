// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using System.Net.Sockets;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.VisualTree;
using ReactiveDB.UI.Tests.Features.Links;
using ReactiveDB.UI.Tests.Features.Transfer;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Sources;

namespace ReactiveDB.UI.Tests.Features.Sources;

/// <summary>Checks that the result of a connection test belongs to the settings that the form shows.</summary>
public sealed class ChangedSettingsTests
{
    /// <summary>Button that tests the settings.</summary>
    private const string Test = "Test connection";

    /// <summary>Text after a change during the test.</summary>
    private const string Changed = "The settings were changed during the test. Test them again.";

    /// <summary>Address of this computer.</summary>
    private const string Here = "127.0.0.1";

    /// <summary>Port of the server.</summary>
    private const string Port = "Port";

    /// <summary>The result of a server that answers after the user has changed the port is not shown below the new port.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ServerTestNamesTheChange() => Interface.RunAsync(static async view =>
    {
        using var server = new TcpListener(IPAddress.Loopback, 0);
        server.Start();
        var connecting = view.Shell.Commands.RunAsync("connect");
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        FormKeys.Enter(view, "Server", Here);
        FormKeys.Enter(view, Port, $"{((IPEndPoint)server.LocalEndpoint).Port}");
        Interface.Click(view.Shell.Dialogs, Test);
        await FailAsync(server, () => FormKeys.Enter(view, Port, "1"));
        await Interface.UntilAsync(() => FormKeys.Shows(view, Changed));
        await CloseAsync(view, connecting);
    });

    /// <summary>The result of a shared database that answers after the user has changed the address is not shown, and the text disappears with the next change.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SharedDatabaseTestNamesTheChange() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        const string address = "Other address";
        var path = directory.File("ada.rdblink");
        var window = new LinkWindow(view);
        await window.ShareAsync(await window.AddShopAsync());
        var password = await window.InviteAsync(path);
        using var server = new TcpListener(IPAddress.Loopback, 0);
        server.Start();
        var connecting = view.Shell.Commands.RunAsync("connect-shared");
        await window.UntilShownAsync(Test);
        window.Enter("Invitation file", path);
        window.Enter("Password of the file", password);
        window.Enter(address, $"{Here}:{((IPEndPoint)server.LocalEndpoint).Port}");
        Interface.Click(view.Shell.Dialogs, Test);
        await FailAsync(server, () => window.Enter(address, $"{Here}:1"));
        await window.UntilTextAsync(Changed);
        window.Enter(address, $"{Here}:2");
        await Assert.That(FormKeys.Shows(view, Changed)).IsFalse();
        await CloseAsync(view, connecting);
    });

    /// <summary>The result does not scroll the field away in which the user types. Without that it is scrolled into view.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ResultsLeaveTheFieldInView() => Interface.RunAsync(static async view =>
    {
        const double width = 900;
        const double height = 420;
        const string server = "Server";
        Interface.Resize(view, width, height);
        var connecting = view.Shell.Commands.RunAsync("connect");
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        var form = Interface.Find<ConnectView>(view.Shell.Dialogs);
        var (scroll, progress) = (form.FindAncestorOfType<ScrollViewer>()!, Interface.Find<ProgressBar>(form));
        foreach (var isTyping in (bool[])[true, false])
        {
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            FormKeys.Enter(view, server, Here);
            FormKeys.Enter(view, Port, $"{((IPEndPoint)listener.LocalEndpoint).Port}");
            var test = Interface.Find<Button>(view.Shell.Dialogs, static button => Interface.NameOf(button) == Test);
            await Assert.That(test.Focus()).IsTrue();
            Interface.Press(view, Avalonia.Input.PhysicalKey.Enter);
            var offset = scroll.Offset;
            await FailAsync(listener, () =>
            {
                if (isTyping)
                {
                    FormKeys.Enter(view, server, "localhost");
                    view.UpdateLayout();
                    offset = scroll.Offset;
                }
            });
            await Interface.UntilAsync(() => !progress.IsVisible);
            view.UpdateLayout();
            var result = Interface.Find<SelectableTextBlock>(form, static text => text.IsEffectivelyVisible && AutomationProperties.GetLiveSetting(text) is AutomationLiveSetting.Polite);
            await Assert.That(result.Text).IsNotEmpty();
            await Assert.That(scroll.Extent.Height).IsGreaterThan(scroll.Viewport.Height);
            await Assert.That(result.TranslatePoint(default, scroll)!.Value.Y < scroll.Viewport.Height).IsNotEqualTo(isTyping);
            await Assert.That(scroll.Offset == offset || !isTyping).IsTrue();
        }

        await CloseAsync(view, connecting);
    });

    /// <summary>Changes the settings while a server keeps the test waiting, and then ends the connection.</summary>
    /// <param name="server">Server that accepts a connection and never answers.</param>
    /// <param name="change">Changes the settings.</param>
    /// <returns>Completion when the server is gone.</returns>
    private static async Task FailAsync(TcpListener server, Action change)
    {
        using var client = await server.AcceptTcpClientAsync();
        change();
        server.Stop();
    }

    /// <summary>Closes the form.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="form">Command that shows the form.</param>
    /// <returns>Completion of the command.</returns>
    private static async Task CloseAsync(MainView view, Task form)
    {
        Interface.Press(view, Avalonia.Input.PhysicalKey.Escape);
        await form;
    }
}
