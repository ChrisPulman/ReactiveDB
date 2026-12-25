// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Features;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Tests.Data.Web;
using ReactiveDB.UI.Tests.Features.Transfer;
using ReactiveDB.UI.Tests.Views;

namespace ReactiveDB.UI.Tests.Features.Web;

/// <summary>Opens files from a server with real key presses.</summary>
public sealed class WebDialogTests
{
    /// <summary>Small table.</summary>
    private const string People = "id,name\n1,Ann\n2,Bo\n";

    /// <summary>Text of the check box for the rare options.</summary>
    private const string More = "More options";

    /// <summary>Name with a space.</summary>
    private const string Spaced = "our people.csv";

    /// <summary>Data file.</summary>
    private const string DataFile = "people.csv";

    /// <summary>Name of a database.</summary>
    private const string Database = "people.dbrx";

    /// <summary>File whose download is stopped.</summary>
    private const string One = "one.csv";

    /// <summary>Question before the window closes.</summary>
    private const string Question = $"Stop \"Downloading {One}\"?";

    /// <summary>Bytes of a file above the smallest limit.</summary>
    private const int Large = 2 << 20;

    /// <summary>A file is downloaded and opened, and only its local path is remembered.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FilesOpenFromAnAddress()
    {
        using var directory = new TemporaryDirectory();
        await using var server = new WebServer();
        var address = $"{server.Add($"{WebServer.PrivatePath}our%20people.csv", People)}?{WebServer.Signature}";
        await Interface.RunAsync(async view =>
        {
            view.Shell.Settings.Update(settings => settings with { WebFolder = directory.Path });
            var running = await WebWindow.OpenAsync(view, WebFeature.OpenWeb);
            await WebWindow.CheckLayoutAsync(view);
            Interface.Type(view, address);
            await Assert.That(WebWindow.Text(view, WebWindow.Address)).IsEqualTo(address);
            await Interface.UntilAsync(() => WebWindow.Text(view, WebWindow.Name) == Spaced);
            await Assert.That(WebWindow.Text(view, WebWindow.Folder)).IsEqualTo(directory.Path);
            FormKeys.Toggle(view, More);
            await WebWindow.CheckLayoutAsync(view);
            Interface.Click(view.Shell.Dialogs, WebWindow.Start);
            await running;
            var session = (FileSession)view.Shell.Sources.Items[^1];
            var item = await FileWindow.ItemAsync(session, Spaced);
            await Assert.That(await SessionReader.TextAsync(session, $"SELECT count(*), max(name) FROM {session.Source(item)}")).IsEqualTo("2|Bo");
            var stored = WebWindow.Stored(view);
            await Assert.That(stored).Contains(Spaced);
            await Assert.That(stored).DoesNotContain("Signature");
            await Assert.That(stored).DoesNotContain("top-secret");
        });
        await Assert.That(await File.ReadAllTextAsync(directory.File(Spaced))).IsEqualTo(People);
    }

    /// <summary>A database opens as a database.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DatabasesOpenFromAnAddress()
    {
        using var directory = new TemporaryDirectory();
        await using var server = new WebServer();
        await using (var session = await SourceFactory.OpenDatabaseAsync(directory.File("source.dbrx"), new NativeOpenOptions { Create = true }, CancellationToken.None))
        {
            await Assert.That(await SessionReader.TextAsync(session, "CREATE TABLE t (id INT); INSERT INTO t VALUES (5); SELECT id FROM t")).IsEqualTo("5");
            await NativeMaintenance.CheckpointAsync(session.Store, null, CancellationToken.None);
        }

        var address = server.Add("/shop.dbrx", await File.ReadAllBytesAsync(directory.File("source.dbrx")));
        var folder = Directory.CreateDirectory(directory.File("downloads")).FullName;
        await Interface.RunAsync(async view =>
        {
            await await WebWindow.DownloadAsync(view, address, folder);
            await Assert.That(view.Shell.Sources.Items[^1].Name).Contains("shop");
            await Assert.That(await SessionReader.TextAsync(view.Shell.Sources.Items[^1], "SELECT id FROM t")).IsEqualTo("5");
        });
    }

    /// <summary>Wrong addresses are explained in the form, and nothing is stored.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WrongAddressesStayInTheForm()
    {
        using var directory = new TemporaryDirectory();
        await using var server = new WebServer();
        var address = server.Add("/sales.csv", new byte[Large]);
        await Interface.RunAsync(async view =>
        {
            var running = await WebWindow.DownloadAsync(view, "https://ann:hunter2@example.com/a.csv", directory.Path);
            await WebWindow.ShowsAsync(view, "Remove the user name and password");
            await Assert.That(server.Requests).IsEmpty();
            FormKeys.Enter(view, WebWindow.Address, "http://example.com/a.csv");
            Interface.Press(view, PhysicalKey.Enter);
            await WebWindow.ShowsAsync(view, "Use an address that starts with https");
            FormKeys.Enter(view, WebWindow.Address, $"{server.Address}/none.csv");
            Interface.Press(view, PhysicalKey.Enter);
            await WebWindow.ShowsAsync(view, "There is no file at this address.");
            await WebWindow.CheckLayoutAsync(view);
            FormKeys.Enter(view, WebWindow.Address, address);
            FormKeys.Toggle(view, More);
            FormKeys.Enter(view, "Largest accepted size in MiB", "1");
            Interface.Press(view, PhysicalKey.Enter);
            await WebWindow.ShowsAsync(view, "The largest accepted size is 1 MiB");
            Interface.Press(view, PhysicalKey.Escape);
            await running;
            await Assert.That(WebWindow.Stored(view)).DoesNotContain("hunter2");
            await Assert.That(view.Shell.Sources.Items).IsEmpty();
        });
        await Assert.That(Directory.GetFileSystemEntries(directory.Path)).IsEmpty();
    }

    /// <summary>An existing file is only replaced after the user has asked for it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExistingFilesNeedPermission()
    {
        using var directory = new TemporaryDirectory();
        await using var server = new WebServer();
        var address = server.Add("/people.csv", People);
        await File.WriteAllTextAsync(directory.File(DataFile), "old");
        await File.WriteAllTextAsync(directory.File(Database), "old");
        await Interface.RunAsync(async view =>
        {
            var running = await WebWindow.DownloadAsync(view, address, directory.Path);
            await WebWindow.ShowsAsync(view, "Enter another name, such as people-2.csv.");
            FormKeys.Toggle(view, "Replace an existing file with this name");
            FormKeys.Enter(view, WebWindow.Name, Database);
            Interface.Press(view, PhysicalKey.Enter);
            await WebWindow.ShowsAsync(view, "a database is never replaced");
            FormKeys.Enter(view, WebWindow.Name, "../people.csv");
            Interface.Press(view, PhysicalKey.Enter);
            await WebWindow.ShowsAsync(view, "Enter one without folders");
            await Assert.That(await File.ReadAllTextAsync(directory.File(DataFile))).IsEqualTo("old");
            FormKeys.Enter(view, WebWindow.Name, DataFile);
            Interface.Press(view, PhysicalKey.Enter);
            await running;
        });
        await Assert.That(await File.ReadAllTextAsync(directory.File(DataFile))).IsEqualTo(People);
        await Assert.That(await File.ReadAllTextAsync(directory.File(Database))).IsEqualTo("old");
    }

    /// <summary>Several downloads run at once, never to the same name, and the interface can be used meanwhile.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DownloadsRunTogether()
    {
        using var directory = new TemporaryDirectory();
        await using var server = new WebServer();
        var (first, second) = (server.Add($"/{One}", People), server.Add("/two.csv", People));
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await Interface.RunAsync(async view =>
        {
            server.Before = request => request.IsFirstByte ? Task.CompletedTask : gate.Task;
            var one = await WebWindow.DownloadAsync(view, first, directory.Path);
            await Interface.UntilAsync(() => view.Shell.Work.Items.Value.Count == 1 && !view.Shell.Dialogs.IsOpen);
            var again = await WebWindow.DownloadAsync(view, first, directory.Path);
            await WebWindow.ShowsAsync(view, "is being downloaded to this folder already");
            Interface.Press(view, PhysicalKey.Escape);
            await again;
            var two = await WebWindow.DownloadAsync(view, second, directory.Path);
            await Interface.UntilAsync(() => view.Shell.Work.Items.Value.Count > 1 && !view.Shell.Dialogs.IsOpen);
            gate.SetResult();
            await Task.WhenAll(one, two);
            await Assert.That(view.Shell.Sources.Items.Count).IsEqualTo(server.Files.Count);
        });
    }

    /// <summary>The user can stop a download in the status bar, and the form then offers the same values again.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CanceledDownloadsCanStartAgain()
    {
        using var directory = new TemporaryDirectory();
        await using var server = new WebServer();
        var address = $"{server.Add($"{WebServer.PrivatePath}one.csv", People)}?{WebServer.Signature}";
        await Interface.RunAsync(async view =>
        {
            server.Before = static request => request.IsFirstByte ? Task.CompletedTask : Task.Delay(Timeout.Infinite);
            var running = await WebWindow.DownloadAsync(view, address, directory.Path);
            await Interface.UntilAsync(() => view.Shell.Work.Items.Value.Count == 1 && !view.Shell.Dialogs.IsOpen);
            view.Shell.Work.Items.Value[0].Cancel();
            await running;
            await Assert.That(Directory.GetFileSystemEntries(directory.Path)).IsEmpty();
            await Assert.That(WebWindow.Stored(view)).DoesNotContain("top-secret");
            server.Before = null;
            running = await WebWindow.OpenAsync(view, WebFeature.OpenWeb);
            await Assert.That(WebWindow.Text(view, WebWindow.Address)).IsEqualTo(address);
            await Interface.UntilAsync(() => WebWindow.Text(view, WebWindow.Name) == One);
            Interface.Press(view, PhysicalKey.Enter);
            await running;
            running = await WebWindow.OpenAsync(view, WebFeature.OpenWeb);
            await Assert.That(WebWindow.Text(view, WebWindow.Address)).IsEqualTo(string.Empty);
            Interface.Press(view, PhysicalKey.Escape);
            await running;
        });
    }

    /// <summary>Closing the window asks about a running download. It continues, or it ends without a trace.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ClosingAsksAboutDownloads()
    {
        using var directory = new TemporaryDirectory();
        await using var server = new WebServer();
        var address = server.Add($"/{One}", People);
        var running = Task.CompletedTask;
        await Interface.RunAsync(async view =>
        {
            server.Before = static request => request.IsFirstByte ? Task.CompletedTask : Task.Delay(Timeout.Infinite);
            running = await WebWindow.DownloadAsync(view, address, directory.Path);
            await Interface.UntilAsync(() => view.Shell.Work.Items.Value.Count == 1 && !view.Shell.Dialogs.IsOpen);
            await Interface.UntilAsync(() => Directory.GetFileSystemEntries(directory.Path).Length == 1);
            var closing = view.Shell.CanCloseAsync();
            await WebWindow.ShowsAsync(view, Question);
            await WebWindow.CheckLayoutAsync(view);
            Interface.Press(view, PhysicalKey.Escape);
            await Assert.That(await closing).IsFalse();
            await Assert.That(view.Shell.Work.Items.Value.Count).IsEqualTo(1);
            closing = view.Shell.CanCloseAsync();
            await WebWindow.ShowsAsync(view, Question);
            Interface.Click(view.Shell.Dialogs, "Stop and close");
            await Assert.That(await closing).IsTrue();
        });
        await running;
        await Assert.That(Directory.GetFileSystemEntries(directory.Path)).IsEmpty();
    }

    /// <summary>A download that ends while the user is asked about closing is opened when the application stays open.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FinishedDownloadsWaitForTheAnswer()
    {
        using var directory = new TemporaryDirectory();
        await using var server = new WebServer();
        var address = server.Add($"/{One}", People);
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await Interface.RunAsync(async view =>
        {
            server.Before = request => request.IsFirstByte ? Task.CompletedTask : gate.Task;
            var running = await WebWindow.DownloadAsync(view, address, directory.Path);
            await Interface.UntilAsync(() => view.Shell.Work.Items.Value.Count == 1 && !view.Shell.Dialogs.IsOpen);
            var closing = view.Shell.CanCloseAsync();
            await WebWindow.ShowsAsync(view, Question);
            gate.SetResult();
            await Interface.UntilAsync(() => File.Exists(directory.File(One)) && view.Shell.Work.Items.Value.Count == 0);
            await Assert.That(view.Shell.Sources.Items).IsEmpty();
            Interface.Press(view, PhysicalKey.Escape);
            await Assert.That(await closing).IsFalse();
            await running;
            await Assert.That(view.Shell.Sources.Items.Count).IsEqualTo(1);
        });
    }
}
