// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography.X509Certificates;
using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Links;
using ReactiveDB.UI.Features.Links;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Tests.Data.Links;
using ReactiveDB.UI.Tests.Features.Transfer;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;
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

    /// <summary>Button that stops a query or the attempts to connect.</summary>
    private const string CancelButton = "Cancel";

    /// <summary>Part of the status while the server cannot be reached.</summary>
    private const string EarlierRows = "you see the earlier rows";

    /// <summary>Command that ends the sharing of a database.</summary>
    private const string StopSharing = "stop-sharing";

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
        await window.UntilTextAsync("Ask the owner to check Activity");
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
        Interface.Press(view, PhysicalKey.End, RawInputModifiers.Control);
        await Assert.That(window.Table.Selected).IsEqualTo(count - 1);
        var details = await DetailsAsync();
        _ = await remote.ExecuteAsync(LinkWindow.Operation, CancellationToken.None);
        await Interface.UntilAsync(() => window.Table.Count > count);
        window.Table.FocusRows();
        await Assert.That(window.Table.Selected).IsEqualTo(window.Table.Count - 1);
        await Assert.That(await DetailsAsync()).IsEqualTo(details);

        async Task<string> DetailsAsync()
        {
            Interface.Press(view, PhysicalKey.Enter);
            await Interface.UntilAsync(() => window.Shell.Dialogs.IsOpen);
            var text = Interface.Find<SelectableTextBlock>(window.Shell.Dialogs).Text!;
            Interface.Press(view, PhysicalKey.Escape);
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
        await Interface.SubmitAsync(window.Shell.Dialogs, forgetting, action);
        await LinkWindow.UntilShownAsync("Share this database…", view);
        await Assert.That(window.Shell.Commands.Find(StopSharing)!.IsReady(new(window.Shell, shop))).IsFalse();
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
        Interface.Press(view, PhysicalKey.Escape);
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
        await Interface.SubmitAsync(window.Shell.Dialogs, shared, share);
        await window.UntilTextAsync("memory 1 is shared");
        window.Go(ShareView.OperationsTab);
        await Interface.UntilAsync(() => window.Table.Count == 1);
    });

    /// <summary>A query waits while the database is not shared, and runs again by itself afterwards. The earlier rows stay until then with the chosen one and the keyboard.</summary>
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
        var page = (OperationPage)window.Shell.Pages.Current!;
        var grid = page.Results.Grid;
        await Assert.That(grid.Focus()).IsTrue();
        grid.Select(1, 1);
        await StopWithClientAsync(window, new(window.Shell, shop));
        await window.UntilStatusAsync("Reconnecting");
        await Assert.That(grid.IsEffectivelyVisible).IsTrue();
        await Assert.That(grid.IsFocused).IsTrue();
        await Assert.That(grid.Current).IsEqualTo((1, 1));
        await StartAgainAsync(window, view, shop);
        window.Shell.Pages.Activate(page);
        await window.UntilStatusAsync(AllRows);
        await Assert.That(grid.Current).IsEqualTo((1, 1));
        await Assert.That(grid.IsFocused).IsTrue();
        await Assert.That(grid.Source!.Count).IsEqualTo(1 + 1 + 1);
    });

    /// <summary>An earlier server without live queries is asked once for each run, and again after an interruption.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task AsksAnOrdinaryServer() => Interface.RunAsync(static async view =>
    {
        await using var server = LinkServer.Start(new()
        {
            [LinkWindow.Operation] = "SELECT range AS id FROM range(3)",
            [LinkProtocol.ListOperation] = $"SELECT '{LinkWindow.Operation}' AS name, 'query' AS kind",
        });
        var window = new LinkWindow(view);
        var identity = new LinkIdentity(
            X509CertificateLoader.LoadPkcs12(server.Certificates.Client.Export(X509ContentType.Pkcs12), null, X509KeyStorageFlags.Exportable),
            [X509CertificateLoader.LoadCertificate(server.Certificates.Root.RawData)]);
        var remote = await LinkSession.OpenAsync(new("Earlier shop", [LinkAddresses.Localhost], server.Port), identity, CancellationToken.None);
        await window.Shell.Sources.AddAsync(remote, null);
        await Assert.That(remote.SupportsLiveQueries).IsFalse();
        await Assert.That(remote.ConnectionState).IsNull();
        await Assert.That(() => remote.WatchQueryAsync(LinkWindow.Operation, CancellationToken.None)).Throws<NotSupportedException>();
        await window.RunAsync(remote, LinkWindow.Operation);
        await window.UntilStatusAsync(AllRows);
        var page = (OperationPage)window.Shell.Pages.Current!;
        var grid = page.Results.Grid;
        var cancel = Interface.Find<Button>(page.View, static button => Interface.NameOf(button) == CancelButton);
        await Assert.That(cancel.IsEnabled).IsFalse();
        var port = server.Suspend();
        page.Run();
        await window.UntilStatusAsync(EarlierRows);
        await Assert.That(grid.IsEffectivelyVisible).IsTrue();
        Interface.Click(cancel);
        await Assert.That(page.Status).Contains("Run the query again when it is available.");
        page.Run();
        await window.UntilStatusAsync(EarlierRows);
        server.Resume(port);
        await window.UntilStatusAsync(AllRows);
        await Assert.That(grid.Source!.Count).IsEqualTo(1 + 1 + 1);
    });

    /// <summary>The page of a query that reads an attached database asks for its rows once, and does not call them live.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task AsksOnceForAttachedDatabases() => Interface.RunAsync(static async view =>
    {
        SharedOperation[] operations = [new(LinkWindow.Operation, "SELECT id FROM other.items", false), new("items.own", "SELECT 1 AS id", false)];
        await using var fixture = await LinkFixture.StartAsync(string.Empty, operations);
        var (_, identity) = fixture.Invite(LinkWindow.Person);
        fixture.Update(operations);
        _ = await ((NativeSession)fixture.Database).AttachAsync("other", ":memory:", false, CancellationToken.None);
        _ = await fixture.Database.ExecuteAsync("CREATE TABLE other.items (id INTEGER); INSERT INTO other.items VALUES (1), (2), (3)", CancellationToken.None);
        var window = new LinkWindow(view);
        var remote = await fixture.ConnectAsync(identity);
        await window.Shell.Sources.AddAsync(remote, null);
        await Assert.That(remote.SupportsLiveQueries).IsTrue();
        await window.RunAsync(remote, LinkWindow.Operation);
        var page = (OperationPage)window.Shell.Pages.Current!;
        await Assert.That(page.Status).DoesNotContain("live results");
        await window.UntilStatusAsync(AllRows);
        await Assert.That(page.Status).StartsWith(AllRows);
    });

    /// <summary>After an interruption, the page does not run a command that has taken the name of its query, and says when the query is gone.</summary>
    /// <param name="isCommand">Whether a command has the name now. Otherwise nothing has it.</param>
    /// <param name="message">Expected explanation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true, $"'{LinkWindow.Operation}' is a command now, so it was not run.")]
    [Arguments(false, $"Shop does not offer '{LinkWindow.Operation}' any more, so it was not run.")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task NeverRunsACommandByItself(bool isCommand, string message) => Interface.RunAsync(async view =>
    {
        await using var fixture = await StartAttachedAsync();
        var window = new LinkWindow(view);
        var page = await OpenAttachedAsync(window, fixture);
        var cancel = Interface.Find<Button>(page.View, static button => Interface.NameOf(button) == CancelButton);
        var port = fixture.Host.Port;
        await fixture.Host.DisposeAsync();
        page.Run();
        await window.UntilStatusAsync(EarlierRows);
        fixture.Start(port, isCommand ? [new(LinkWindow.Operation, "INSERT INTO items VALUES (1)", true)] : []);
        await Interface.UntilAsync(() => !cancel.IsEnabled);
        await Assert.That(await SessionReader.TextAsync(fixture.Database, "SELECT count(*) FROM items")).IsEqualTo("0");
        await Assert.That(page.Status).IsEqualTo("Not run");
        await window.UntilTextAsync(message);
    });

    /// <summary>The page offers its rows for a copy only as a part when the result was stopped or cut.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OffersPartsAsParts() => Interface.RunAsync(static async view =>
    {
        await using var fixture = await StartAttachedAsync();
        var page = await OpenAttachedAsync(new(view), fixture);
        await Assert.That(page.Offer!.IsComplete).IsTrue();
        var whole = page.Results.Selected!;
        page.Results.Show([whole with { IsStopped = true }], true);
        await Assert.That(page.Offer!.IsComplete).IsFalse();
        page.Results.Show([whole with { Truncated = true }], true);
        await Assert.That(page.Offer!.IsComplete).IsFalse();
    });

    /// <summary>A connection state that arrives after its rows does not hide that they are live, and the end of the query does.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ShowsLateStatesAndTheEnd() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        var window = new LinkWindow(view);
        var shop = await window.AddShopAsync();
        await window.ShareAsync(shop);
        var remote = await window.ConnectAsync(directory.File(Invitation), await window.InviteAsync(directory.File(Invitation)));
        await window.RunAsync(remote, LinkWindow.Operation);
        await window.UntilStatusAsync(AllRows);
        var page = (OperationPage)window.Shell.Pages.Current!;
        page.ShowConnectionState(DatabaseLinkConnectionState.Connecting);
        await Assert.That(page.Status).Contains("Connecting. Earlier rows remain visible.");
        page.ShowConnectionState(DatabaseLinkConnectionState.Connected);
        await Assert.That(page.Status).StartsWith("Live").And.Contains(AllRows);
        await shop.DisposeAsync();
        await window.UntilStatusAsync("The shared query ended. Run again to resume.");
        page.ShowConnectionState(DatabaseLinkConnectionState.Reconnecting);
        await Assert.That(page.Status).Contains("ended");
    });

    /// <summary>The buttons above the rows of a shared query keep their places and the keyboard, so that a late click on Cancel does not ask for the rows again.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ButtonsKeepTheirPlaces() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        const string stopped = "Live query stopped. Run again to resume.";
        var window = new LinkWindow(view);
        var shop = await window.AddShopAsync();
        await window.ShareAsync(shop);
        var remote = await window.ConnectAsync(directory.File(Invitation), await window.InviteAsync(directory.File(Invitation)));
        await window.RunAsync(remote, LinkWindow.Operation);
        await window.UntilStatusAsync(AllRows);
        var page = (OperationPage)window.Shell.Pages.Current!;
        var run = Interface.Find<Button>(page.View, static button => Interface.NameOf(button) == "Run again");
        var cancel = Interface.Find<Button>(page.View, static button => Interface.NameOf(button) == CancelButton);
        await Assert.That(cancel is { IsEffectivelyVisible: true, IsEnabled: true }).IsTrue();
        Interface.Click(cancel);
        await window.UntilStatusAsync(stopped);
        await Assert.That(cancel.IsEnabled).IsFalse();
        await Assert.That(run.Focus()).IsTrue();
        Interface.Press(view, PhysicalKey.Enter);
        await Interface.UntilAsync(() => cancel.IsEnabled);
        await Assert.That(run is { IsFocused: true, IsEffectivelyVisible: true }).IsTrue();
        await window.UntilStatusAsync(AllRows);
        await StopWithClientAsync(window, new(window.Shell, shop));
        await window.UntilStatusAsync("Reconnecting");
        Interface.Click(cancel);
        await Assert.That(page.Status).EndsWith(stopped);
        await Assert.That(page.Results.Grid.IsFocused).IsTrue();
        Interface.Click(cancel);
        await Assert.That(page.Status).EndsWith(stopped);
    });

    /// <summary>When the server refuses the query, the keyboard goes from the rows, which are not shown any more, to the button that runs it again.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FailureLeavesTheKeyboardInThePage() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        var window = new LinkWindow(view);
        var shop = await window.AddShopAsync();
        await window.ShareAsync(shop);
        var remote = await window.ConnectAsync(directory.File(Invitation), await window.InviteAsync(directory.File(Invitation)));
        await window.RunAsync(remote, LinkWindow.Operation);
        await window.UntilStatusAsync(AllRows);
        var page = (OperationPage)window.Shell.Pages.Current!;
        await Assert.That(page.Results.Grid.Focus()).IsTrue();
        _ = await shop.ExecuteAsync("DROP TABLE items", CancellationToken.None);
        await Interface.UntilAsync(() => !page.Results.Grid.IsEffectivelyVisible);
        await Assert.That(Interface.Focused(view) is Button button && Interface.NameOf(button) == "Run again").IsTrue();
        _ = await shop.ExecuteAsync("CREATE TABLE items (id INTEGER, name VARCHAR); INSERT INTO items VALUES (4, 'Nib')", CancellationToken.None);
        Interface.Press(view, PhysicalKey.Enter);
        await window.UntilStatusAsync("1 row");
    });

    /// <summary>After the last shared query was removed with its button, which cannot be used any more, the keyboard stays in the list.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RemovalLeavesTheKeyboardInTheList() => Interface.RunAsync(static async view =>
    {
        const string remove = "Remove operation";
        var window = new LinkWindow(view);
        var shop = await window.AddShopAsync();
        await window.ShareAsync(shop);
        window.Go(ShareView.OperationsTab);
        await Assert.That(window.Table.Count).IsEqualTo(1);
        var button = Interface.Find<Button>(window.Table, static button => Interface.NameOf(button) == "Remove…");
        await Assert.That(button.Focus(NavigationMethod.Tab)).IsTrue();
        Interface.Press(view, PhysicalKey.Enter);
        await window.UntilShownAsync(remove);
        Interface.Click(window.Shell.Dialogs, remove);
        await Interface.UntilAsync(() => window.Table.Count == 0);
        await Assert.That(button.IsEffectivelyEnabled).IsFalse();
        await Interface.UntilAsync(() => FocusFinder.IsWithin(window.Table));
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
        await Interface.SubmitAsync(window.Shell.Dialogs, sharing, "Save");
        await window.UntilTextAsync($"{name} was saved.");
        window.Go(ShareView.OperationsTab);
        await Interface.UntilAsync(() => window.Table.Selected >= 0);
        Interface.Click(view, nameof(Test));
        await window.UntilTextAsync($"{name} works");
        Interface.Press(view, PhysicalKey.Escape);
        await Interface.UntilAsync(() => !window.Shell.Dialogs.IsOpen);
        window.Go(ShareView.OperationsTab);
        Interface.Press(view, PhysicalKey.Delete);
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
        await Interface.SubmitAsync(window.Shell.Dialogs, sharing, "Save");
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
        Interface.Press(view, PhysicalKey.ArrowDown);
        window.Enter("Password of the file", password);
        window.Enter("Save as", path);
        Interface.Click(window.Shell.Dialogs, save);
        await window.UntilTextAsync("Exported to");
        using var authority = LinkKeyFile.Open(path, password);
        await Assert.That(authority.HasPrivateKey).IsTrue();

        Interface.Click(view, "Renew or replace…");
        await window.UntilShownAsync(replace);
        Interface.Press(view, PhysicalKey.ArrowDown);
        Interface.Press(view, PhysicalKey.ArrowDown);
        window.Enter("Certificate authority", path);
        window.Enter("Password of the authority", password[1..]);
        Interface.Click(window.Shell.Dialogs, replace);
        await window.UntilTextAsync("Check its password");
        window.Enter("Password of the authority", password);
        Interface.Click(window.Shell.Dialogs, replace);
        await window.UntilTextAsync("The certificates of this computer were replaced.");
        await Assert.That(window.Shell.Dialogs.IsOpen).IsFalse();
    });

    /// <summary>Shares a query that reads an attached database, whose page therefore asks for its rows once.</summary>
    /// <returns>The running fixture with an empty table of its own.</returns>
    private static async Task<LinkFixture> StartAttachedAsync()
    {
        var fixture = await LinkFixture.StartAsync("CREATE TABLE items (id INTEGER)");
        _ = await ((NativeSession)fixture.Database).AttachAsync("other", ":memory:", false, CancellationToken.None);
        _ = await fixture.Database.ExecuteAsync("CREATE TABLE other.items (id INTEGER); INSERT INTO other.items VALUES (1), (2), (3)", CancellationToken.None);
        return fixture;
    }

    /// <summary>Opens the page of the shared query.</summary>
    /// <param name="window">Window.</param>
    /// <param name="fixture">Shared database.</param>
    /// <returns>The page with its rows.</returns>
    private static async Task<OperationPage> OpenAttachedAsync(LinkWindow window, LinkFixture fixture)
    {
        var (_, identity) = fixture.Invite(LinkWindow.Person);
        fixture.Update(new SharedOperation(LinkWindow.Operation, "SELECT id FROM other.items", false));
        var remote = await fixture.ConnectAsync(identity);
        await window.Shell.Sources.AddAsync(remote, null);
        await window.RunAsync(remote, LinkWindow.Operation);
        await window.UntilStatusAsync(AllRows);
        return (OperationPage)window.Shell.Pages.Current!;
    }

    /// <summary>Shares a database again with its button.</summary>
    /// <param name="window">Window.</param>
    /// <param name="view">Main view.</param>
    /// <param name="database">Database that was shared before.</param>
    /// <returns>Completion when clients can connect.</returns>
    private static async Task StartAgainAsync(LinkWindow window, MainView view, IDataSession database)
    {
        _ = window.Shell.OpenSource(database, ShareSection.Id);
        await LinkWindow.UntilShownAsync("Start sharing", view);
        Interface.Click(view, "Start sharing");
        await LinkWindow.UntilShownAsync("Stop sharing", view);
    }

    /// <summary>Confirms closing the persistent connection while the query is live.</summary>
    /// <param name="window">Sharing window.</param>
    /// <param name="target">Database to take offline.</param>
    /// <returns>Completion of the host shutdown.</returns>
    private static async Task StopWithClientAsync(LinkWindow window, CommandTarget target)
    {
        var stopping = window.Shell.Commands.RunAsync(StopSharing, target);
        await Interface.UntilAsync(() => window.Shell.Dialogs.IsOpen);
        await Interface.SubmitAsync(window.Shell.Dialogs, stopping, "Stop sharing");
    }
}
