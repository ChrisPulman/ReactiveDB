// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using ReactiveDB.UI.Data.Links;
using ReactiveDB.UI.Tests.Data.Links;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Links;

namespace ReactiveDB.UI.Tests.Features.Links;

/// <summary>Checks operations and clients that the owner adds to a shared database.</summary>
public sealed class ShareAddingTests
{
    /// <summary>Button that runs an operation without changing anything.</summary>
    private const string TestButton = "Test";

    /// <summary>A new operation is selected, so that the test after it runs the new one.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SelectsNewOperation() => Interface.RunAsync(static async view =>
    {
        const string save = "Save";
        const string name = "items.count";
        var window = new LinkWindow(view);
        await window.ShareAsync(await window.AddShopAsync());
        window.Go(ShareView.OperationsTab);
        Interface.Click(view, "Add operation…");
        await window.UntilShownAsync(save);
        window.Enter("Name", name);
        window.Enter("SQL", "SELECT count(*) AS n FROM items");
        Interface.Click(window.Shell.Dialogs, save);
        await window.UntilTextAsync($"{name} was saved");
        await Interface.UntilAsync(() => window.Table.Count > 1);
        await Assert.That(window.Table.Selected).IsEqualTo(1);
    });

    /// <summary>A test ends at the time limit like the request of a client, and says so.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TestHasTimeLimit() => Interface.RunAsync(static async view =>
    {
        var window = new LinkWindow(view);
        await window.ShareAsync(await window.AddShopAsync());
        await AddEndlessAsync(window, "1");
        Interface.Click(view, TestButton);
        await window.UntilTextAsync("took longer than its limit of 1 second");
    });

    /// <summary>A source cannot close while a test uses it, and closes after the test was canceled.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TestKeepsSourceOpen() => Interface.RunAsync(static async view =>
    {
        const string limit = "3600";
        var window = new LinkWindow(view);
        var shop = await window.AddShopAsync();
        await window.ShareAsync(shop);
        await AddEndlessAsync(window, limit);
        Interface.Click(view, TestButton);
        await Interface.UntilAsync(() => window.Shell.Work.Items.Value.Count > 0);
        await Assert.That(await window.Shell.Sources.CloseAsync(shop)).IsFalse();
        await window.UntilTextAsync("is in use");
        window.Shell.Work.Cancel();
        await Interface.UntilAsync(() => window.Shell.Work.Items.Value.Count == 0);
        await Assert.That(window.Shell.Sources.Items).Contains(shop);
    });

    /// <summary>The Tab key goes from the chosen part to its buttons and back, without a stop at every other part.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TabKeyLeavesParts() => Interface.RunAsync(static async view =>
    {
        const string clients = "Clients";
        var window = new LinkWindow(view);
        await window.ShareAsync(await window.AddShopAsync());
        window.Go(ShareView.ClientsTab);
        _ = Interface.Find<TabStripItem>(view, static item => item.Content is clients).Focus();
        Interface.Press(view, PhysicalKey.Tab);
        await Assert.That(FocusFinder.Current(view) is Button { Content: "Invite someone…" }).IsTrue();
        Interface.Press(view, PhysicalKey.Tab, RawInputModifiers.Shift);
        await Assert.That(FocusFinder.Current(view) is TabStripItem { Content: clients }).IsTrue();
    });

    /// <summary>A client of a shared database is not offered to stop sharing it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OffersSharingOnlyToOwner() => Interface.RunAsync(static async view =>
    {
        var window = new LinkWindow(view);
        await using var fixture = await LinkFixture.StartAsync(string.Empty);
        var (_, identity) = fixture.Invite(LinkWindow.Person);
        fixture.Update();
        await using var shared = await fixture.ConnectAsync(identity);
        foreach (var name in (string[])["share", "stop-sharing", "forget-sharing"])
        {
            await Assert.That(window.Shell.Commands.Find(name)!.Accepts(shared)).IsFalse().Because(name);
        }
    });

    /// <summary>A new invitation replaces the open connection, because its access may have been withdrawn. The same invitation keeps it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task UsesNewInvitation() => Interface.RunAsync(static async view =>
    {
        using var directory = new TemporaryDirectory();
        var paths = (First: directory.File("first.rdblink"), Second: directory.File("second.rdblink"));
        var window = new LinkWindow(view);
        await window.ShareAsync(await window.AddShopAsync());
        var passwords = (First: await window.InviteAsync(paths.First), Second: await window.InviteAsync(paths.Second));
        var first = await window.ConnectAsync(paths.First, passwords.First);
        await Assert.That(await window.ConnectAsync(paths.First, passwords.First)).IsSameReferenceAs(first);
        var second = await window.ConnectAsync(paths.Second, passwords.Second);
        await Assert.That(second.Fingerprint).IsNotEqualTo(first.Fingerprint);
        await Assert.That(window.Shell.Sources.Items).DoesNotContain(first);
        await window.RunAsync(second, LinkWindow.Operation);
        await window.UntilStatusAsync("3 rows");
    });

    /// <summary>A certificate of another authority is refused in the form, because its owner could never connect.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RefusesForeignCertificate() => Interface.RunAsync(static async view =>
    {
        const string add = "Add client";
        using var directory = new TemporaryDirectory();
        var path = directory.File("stranger.crt");
        var now = TimeProvider.System.GetUtcNow();
        using (var authority = LinkIssuer.CreateAuthority("Stranger", now))
        using (var stranger = LinkIssuer.IssueClient(authority, "Stranger", 1, now))
        {
            await File.WriteAllTextAsync(path, stranger.ExportCertificatePem());
        }

        var window = new LinkWindow(view);
        await window.ShareAsync(await window.AddShopAsync());
        window.Go(ShareView.ClientsTab);
        Interface.Click(view, "Add by certificate…");
        await window.UntilShownAsync(add);
        window.Enter("Certificate of the client", path);
        window.Enter("Name", LinkWindow.Person);
        Interface.Click(window.Shell.Dialogs, add);
        await window.UntilTextAsync("This client could never connect");
        Interface.Press(view, PhysicalKey.Escape);
        await Interface.UntilAsync(() => !window.Shell.Dialogs.IsOpen);
        await Assert.That(window.Table.Count).IsEqualTo(0);
    });

    /// <summary>Adds a query that never ends and selects it.</summary>
    /// <param name="window">Window with a shared database.</param>
    /// <param name="seconds">Time limit.</param>
    /// <returns>Completion when it is in the list.</returns>
    private static async Task AddEndlessAsync(LinkWindow window, string seconds)
    {
        const string save = "Save";
        window.Go(ShareView.OperationsTab);
        Interface.Click(window.Table, "Add operation…");
        await window.UntilShownAsync(save);
        window.Enter("Name", "endless");
        window.Enter("SQL", "SELECT count(*) AS n FROM range(100000000) a, range(100000) b");
        window.Enter("Time limit in seconds", seconds);
        Interface.Click(window.Shell.Dialogs, save);
        await Interface.UntilAsync(() => window.Table.Selected == 1);
    }
}
