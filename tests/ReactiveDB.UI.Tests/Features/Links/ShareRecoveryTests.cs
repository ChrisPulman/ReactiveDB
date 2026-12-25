// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Net;
using System.Net.Sockets;
using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Features.Links;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Links;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views.Links;

namespace ReactiveDB.UI.Tests.Features.Links;

/// <summary>Checks that a step that fails leaves everything as it was.</summary>
public sealed class ShareRecoveryTests
{
    /// <summary>An invitation that cannot be written leaves no client behind, and the message names the folder of the user.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ForgetsClientWithoutFile() => Interface.RunAsync(static async view =>
    {
        using var directory = new TemporaryDirectory();
        var folder = directory.File("missing");
        var window = new LinkWindow(view);
        await window.ShareAsync(await window.AddShopAsync());
        window.Go(ShareView.ClientsTab);
        Interface.Click(view, "Invite someone…");
        await window.UntilShownAsync("Create invitation");
        Interface.Type(view, LinkWindow.Person);
        window.Enter("Save as", Path.Combine(folder, "ada.rdblink"));
        Interface.Press(view, PhysicalKey.Enter);
        await window.UntilTextAsync($"The folder '{folder}' does not exist");
        Interface.Press(view, PhysicalKey.Escape);
        await Interface.UntilAsync(() => !window.Shell.Dialogs.IsOpen);
        await window.UntilTextAsync("Nobody was invited yet.");
        await Assert.That(window.Table.Count).IsEqualTo(0);
    });

    /// <summary>The owner reads the whole reason of a failed request, because the list has no room for it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TellsWholeReason() => Interface.RunAsync(static async view =>
    {
        // The client asks for the operations when it connects and after a failure.
        const int requests = 3;
        using var directory = new TemporaryDirectory();
        var path = directory.File("ada.rdblink");
        var window = new LinkWindow(view);
        var shop = await window.AddShopAsync();
        await window.ShareAsync(shop);
        var remote = await window.ConnectAsync(path, await window.InviteAsync(path));
        _ = await shop.ExecuteAsync("DROP TABLE items", CancellationToken.None);
        await Assert.That(async () => await remote.RunAsync(LinkWindow.Operation, CancellationToken.None)).Throws<InvalidOperationException>();
        _ = window.Shell.OpenSource(shop, ShareSection.Id);
        window.Go(ShareView.ActivityTab);
        await Interface.UntilAsync(() => window.Table.Count > requests - 1);
        window.Table.FocusRows();
        window.Table.Grid.Select(1, 0);
        Interface.Press(view, PhysicalKey.Enter);
        await window.UntilTextAsync("Failed: ");
        await window.UntilTextAsync("from 127.0.0.1");
    });

    /// <summary>Settings with a port of another program keep the database shared at its old port.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task KeepsSharingAfterBusyPort() => Interface.RunAsync(static async view =>
    {
        const string save = "Save";
        using var other = new TcpListener(IPAddress.Loopback, 0);
        other.Start();
        var window = new LinkWindow(view);
        var shop = await window.AddShopAsync();
        await window.ShareAsync(shop);
        Interface.Click(view, "Settings…");
        await window.UntilShownAsync(save);
        window.Enter("Port", $"{((IPEndPoint)other.LocalEndpoint).Port}");
        Interface.Click(window.Shell.Dialogs, save);
        await window.UntilTextAsync("is used by another program");
        Interface.Press(view, PhysicalKey.Escape);
        await Interface.UntilAsync(() => !window.Shell.Dialogs.IsOpen);
        await Assert.That(window.Shell.Commands.Find("stop-sharing")!.IsReady(new(window.Shell, shop))).IsTrue();
        await window.UntilTextAsync("memory 1 is shared");
    });

    /// <summary>A shared database is found under the same words as before in the list of commands.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FindsSharingWithSameWords() => Interface.RunAsync(static async view =>
    {
        var window = new LinkWindow(view);
        var shop = await window.AddShopAsync();
        await window.ShareAsync(shop);
        var command = window.Shell.Commands.Find("share")!;
        await Assert.That(FuzzyMatch.Score("share this database", command.TitleOf(new(window.Shell, shop)))).IsNotEqualTo(FuzzyMatch.None);
    });

    /// <summary>The section says why nothing is shared when the settings were damaged, because a message in the status bar disappears.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TellsWhySharingIsGone() => Interface.RunAsync(static async _ =>
    {
        using var directory = new TemporaryDirectory();
        var folder = directory.File(LinkCenter.FolderName);
        await using var session = await SourceFactory.OpenDatabaseAsync(directory.File("shop.dbrx"), true, CancellationToken.None);
        using (var center = new LinkCenter(folder))
        {
            await using var database = center.For(session);
            await database.UpdateAsync(static current => current with { Port = 1 });
        }

        await File.WriteAllTextAsync(Directory.GetFiles(folder, "shared-*")[0], "{");
        using var reopened = new LinkCenter(folder);
        await using var shared = reopened.For(session);
        var header = ShareHeader.Create(static () => { }, static () => { }, static (_, _) => { });
        header.Show(ShareFacts.Read(shared, reopened.Certificates), session.Name);
        var window = new Window { Content = header };
        window.Show();
        var problem = Interface.Find<TextBlock>(header, static text => text is { IsEffectivelyVisible: true, Text: { } shown } && shown.Contains("are damaged", StringComparison.Ordinal));
        await Assert.That(problem.Text).Contains(folder);
        window.Close();
    });
}
