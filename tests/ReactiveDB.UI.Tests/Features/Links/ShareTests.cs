// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Links;
using ReactiveDB.UI.Features.Links;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Tests.Features.Transfer;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views.Links;

namespace ReactiveDB.UI.Tests.Features.Links;

/// <summary>Shares a database and uses it from the same window, with real connections and real keys.</summary>
public sealed class ShareTests
{
    /// <summary>File name of the invitation.</summary>
    private const string Invitation = "ada.rdblink";

    /// <summary>Position of the certificates on the switch.</summary>
    private const int CertificatesTab = 3;

    /// <summary>Part of the status after the query of the test database.</summary>
    private const string AllRows = "3 rows";

    /// <summary>A database is shared, used with an invitation, and withdrawn while it is used.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SharesUsesAndWithdraws() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        var window = new LinkWindow(view);
        var shop = await window.AddShopAsync();
        await window.ShareAsync(shop);
        var section = window.Shell.Pages.Current;
        var remote = await window.ConnectAsync(directory.File(Invitation), await window.InviteAsync(directory.File(Invitation)));
        await window.RunAsync(remote, LinkWindow.Operation);
        await window.UntilStatusAsync(AllRows);

        _ = window.Shell.OpenSource(shop, ShareSection.Id);
        await Assert.That(window.Shell.Pages.Current).IsSameReferenceAs(section);
        window.Go(ShareView.ClientsTab);
        Interface.Click(view, "Withdraw access…");
        await window.UntilShownAsync("Withdraw access");
        Interface.Click(window.Shell.Dialogs, "Withdraw access");
        await LinkWindow.UntilShownAsync("Restore access", view);
        await window.RunAsync(remote, LinkWindow.Operation);
        await window.UntilTextAsync("memory 1 refused the client certificate");
        await window.UntilTextAsync("Ask the owner of the database for a new invitation.");
    });

    /// <summary>The selection in the list of requests follows its request when clients send others.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SelectionFollowsItsRequest() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        var window = new LinkWindow(view);
        var shop = await window.AddShopAsync();
        await window.ShareAsync(shop);
        var remote = await window.ConnectAsync(directory.File(Invitation), await window.InviteAsync(directory.File(Invitation)));
        await window.RunAsync(remote, LinkWindow.Operation);
        await window.UntilStatusAsync(AllRows);
        _ = window.Shell.OpenSource(shop, ShareSection.Id);
        window.Go(ShareView.ActivityTab);
        await Interface.UntilAsync(() => window.Table.Count > 1);
        window.Table.FocusRows();
        var count = window.Table.Count;

        // The oldest request is the last one.
        Interface.Press(view, Avalonia.Input.PhysicalKey.End, Avalonia.Input.RawInputModifiers.Control);
        await Assert.That(window.Table.Selected).IsEqualTo(count - 1);
        var details = await DetailsAsync();
        await window.RunAsync(remote, LinkWindow.Operation);
        await window.UntilStatusAsync(AllRows);
        _ = window.Shell.OpenSource(shop, ShareSection.Id);
        window.Go(ShareView.ActivityTab);
        await Interface.UntilAsync(() => window.Table.Count > count);
        window.Table.FocusRows();
        await Assert.That(window.Table.Selected).IsEqualTo(window.Table.Count - 1);
        await Assert.That(await DetailsAsync()).IsEqualTo(details);

        async Task<string> DetailsAsync()
        {
            Interface.Press(view, Avalonia.Input.PhysicalKey.Enter);
            await Interface.UntilAsync(() => window.Shell.Dialogs.IsOpen);
            var text = Interface.Find<Avalonia.Controls.SelectableTextBlock>(window.Shell.Dialogs).Text!;
            Interface.Press(view, Avalonia.Input.PhysicalKey.Escape);
            await Interface.UntilAsync(() => !window.Shell.Dialogs.IsOpen);
            return text;
        }
    });

    /// <summary>The operations and clients of a database are forgotten after a question, and sharing stops.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ForgetsSharing() => Interface.RunAsync(static async view =>
    {
        const string action = "Forget";
        var window = new LinkWindow(view);
        var shop = await window.AddShopAsync();
        await window.ShareAsync(shop);
        var forgetting = window.Shell.Commands.RunAsync("forget-sharing", new(window.Shell, shop));
        await window.UntilShownAsync(action);
        Interface.Click(window.Shell.Dialogs, action);
        await forgetting;
        await LinkWindow.UntilShownAsync("Share this database…", view);
        await Assert.That(window.Shell.Commands.Find("stop-sharing")!.IsReady(new(window.Shell, shop))).IsFalse();
        });

    /// <summary>A shared database asks before it closes, and Cancel keeps it shared.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task AsksBeforeClosing() => Interface.RunAsync(static async view =>
    {
        const string action = "Stop sharing and close";
        var window = new LinkWindow(view);
        var shop = await window.AddShopAsync();
        await window.ShareAsync(shop);
        var closing = window.Shell.Commands.RunAsync("close-source", new(window.Shell, shop));
        await window.UntilShownAsync(action);
        Interface.Press(view, Avalonia.Input.PhysicalKey.Escape);
        await closing;
        await Assert.That(window.Shell.Sources.Items[^1]).IsSameReferenceAs(shop);
    });

    /// <summary>A port that another program uses is explained in the form, and the next attempt shares each table once.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SharesAfterBusyPort() => Interface.RunAsync(static async view =>
    {
        const string share = "Share";
        using var other = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
        other.Start();
        var window = new LinkWindow(view);
        var shop = await window.AddShopAsync();
        var shared = window.Shell.Commands.RunAsync("share", new(window.Shell, shop));
        await window.UntilShownAsync(share);
        Interface.Click(window.Shell.Dialogs, "All");
        window.Enter("Port", $"{((System.Net.IPEndPoint)other.LocalEndpoint).Port}");
        Interface.Click(window.Shell.Dialogs, share);
        await window.UntilTextAsync("is used by another program");
        window.Enter("Port", $"{LinkAddresses.FreePort()}");
        Interface.Click(window.Shell.Dialogs, share);
        await shared;
        await window.UntilTextAsync("memory 1 is shared");
        window.Go(ShareView.OperationsTab);
        await Interface.UntilAsync(() => window.Table.Count == 1);
    });

    /// <summary>A query waits while the database is not shared, and runs again by itself afterwards.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ContinuesAfterInterruption() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        var window = new LinkWindow(view);
        var shop = await window.AddShopAsync();
        await window.ShareAsync(shop);
        var remote = await window.ConnectAsync(directory.File(Invitation), await window.InviteAsync(directory.File(Invitation)));
        await window.RunAsync(remote, LinkWindow.Operation);
        await window.UntilStatusAsync(AllRows);
        var target = new CommandTarget(window.Shell, shop);
        await window.Shell.Commands.RunAsync("stop-sharing", target);
        Interface.Press(view, Avalonia.Input.PhysicalKey.F5);
        await window.UntilStatusAsync("cannot be reached");
        var rows = window.Shell.Pages.Current;
        _ = window.Shell.OpenSource(shop, ShareSection.Id);
        await LinkWindow.UntilShownAsync("Start sharing", view);
        Interface.Click(view, "Start sharing");
        await LinkWindow.UntilShownAsync("Stop sharing", view);
        window.Shell.Pages.Activate(rows!);
        await window.UntilStatusAsync(AllRows);
    });

    /// <summary>A query of an editor becomes an operation with its columns, and a test shows what clients receive.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SharesQueryOfEditor() => Interface.RunAsync(static async view =>
    {
        const string name = "items.first";
        var window = new LinkWindow(view);
        var shop = await window.AddShopAsync();
        window.Shell.OpenEditor!(shop, "SELECT name FROM items WHERE id = 1", null);
        var sharing = window.Shell.Commands.RunAsync("share-operation");
        await window.UntilShownAsync("Save");
        window.Enter("Name", name);
        Interface.Click(window.Shell.Dialogs, "Save");
        await sharing;
        await window.UntilTextAsync($"{name} was saved.");
        window.Go(ShareView.OperationsTab);
        await Interface.UntilAsync(() => window.Table.Selected >= 0);
        Interface.Click(view, nameof(Test));
        await window.UntilTextAsync($"{name} works");
        Interface.Press(view, Avalonia.Input.PhysicalKey.Escape);
        await Interface.UntilAsync(() => !window.Shell.Dialogs.IsOpen);
        window.Go(ShareView.OperationsTab);
        Interface.Press(view, Avalonia.Input.PhysicalKey.Delete);
        await window.UntilShownAsync("Remove operation");
        Interface.Click(window.Shell.Dialogs, "Remove operation");
        await window.UntilTextAsync($"{name} was removed.");
    });

    /// <summary>The result of a tested command stays when the user was typing while the test ended.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LateTestResultStays() => Interface.RunAsync(static async view =>
    {
        var window = new LinkWindow(view);
        var shop = await window.AddShopAsync();
        window.Shell.OpenEditor!(shop, "DELETE FROM items WHERE id = 1", null);
        var sharing = window.Shell.Commands.RunAsync("share-operation");
        await window.UntilShownAsync("Save");
        window.Enter("Name", "items.remove");
        Interface.Click(window.Shell.Dialogs, "Save");
        await sharing;
        window.Go(ShareView.OperationsTab);
        await Interface.UntilAsync(() => window.Table.Selected >= 0);
        using var typing = Interface.ContinueDuring(window.Shell, "Testing items.remove");
        Interface.Click(view, nameof(Test));
        await FormKeys.StaysAsync(view, "It would change 1 row.");
        Interface.Click(window.Shell.Dialogs, "Close");
        await Interface.UntilAsync(() => !window.Shell.Dialogs.IsOpen);
    });

    /// <summary>The authority is exported with its private key by one form, and used again from that file by another.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ExportsAndImportsCertificates() => Interface.RunAsync(static async view =>
    {
        const string password = "long-enough";
        const string replace = "Replace";
        const string save = "Export";
        using var directory = new TemporaryDirectory();
        var path = directory.File("authority.pfx");
        var window = new LinkWindow(view);
        var shop = await window.AddShopAsync();
        await window.ShareAsync(shop);
        window.Go(CertificatesTab);
        Interface.Click(view, "Export…");
        await window.UntilShownAsync(save);
        Interface.Press(view, Avalonia.Input.PhysicalKey.ArrowDown);
        window.Enter("Password of the file", password);
        window.Enter("Save as", path);
        Interface.Click(window.Shell.Dialogs, save);
        await window.UntilTextAsync("Exported to");
        using var authority = LinkKeyFile.Open(path, password);
        await Assert.That(authority.HasPrivateKey).IsTrue();

        Interface.Click(view, "Renew or replace…");
        await window.UntilShownAsync(replace);
        Interface.Press(view, Avalonia.Input.PhysicalKey.ArrowDown);
        Interface.Press(view, Avalonia.Input.PhysicalKey.ArrowDown);
        window.Enter("Certificate authority", path);
        window.Enter("Password of the authority", password[1..]);
        Interface.Click(window.Shell.Dialogs, replace);
        await window.UntilTextAsync("Check its password");
        window.Enter("Password of the authority", password);
        Interface.Click(window.Shell.Dialogs, replace);
        await window.UntilTextAsync("The certificates of this computer were replaced.");
        await Assert.That(window.Shell.Dialogs.IsOpen).IsFalse();
    });
}
