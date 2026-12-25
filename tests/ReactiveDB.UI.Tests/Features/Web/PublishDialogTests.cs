// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Features;
using ReactiveDB.UI.Features.Transfer;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Tests.Data.Web;
using ReactiveDB.UI.Tests.Features.Transfer;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Features.Web;

/// <summary>Publishes files with real key presses.</summary>
public sealed class PublishDialogTests
{
    /// <summary>Label of the file.</summary>
    private const string Source = "File to publish";

    /// <summary>Label of the address of the file.</summary>
    private const string Data = "New address of the file";

    /// <summary>Label of the address of the manifest.</summary>
    private const string Manifest = "New address of the manifest";

    /// <summary>Name of the published file.</summary>
    private const string FileName = "sales.csv";

    /// <summary>Content of the published file.</summary>
    private const string Content = "id\n1\n";

    /// <summary>Name of a complete database.</summary>
    private const string Copy = "copy.dbrx";

    /// <summary>Title of the last dialog.</summary>
    private const string Published = "The file is published";

    /// <summary>A file is published and can be opened with its manifest. The dialog then shows both addresses.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FilesArePublishedAndOpened()
    {
        using var directory = new TemporaryDirectory();
        await using var server = new WebServer();
        await File.WriteAllTextAsync(directory.File(FileName), Content);
        var folder = Directory.CreateDirectory(directory.File("downloads")).FullName;
        await Interface.RunAsync(async view =>
        {
            var running = await StartAsync(view, directory, $"{server.Address}/new.csv");
            await Interface.UntilAsync(() => WebWindow.Text(view, Manifest) == $"{server.Address}/new.csv.manifest");
            await WebWindow.CheckLayoutAsync(view);
            Interface.Press(view, PhysicalKey.Enter);
            await WebWindow.ShowsAsync(view, Published);
            await WebWindow.CheckLayoutAsync(view);
            Interface.Press(view, PhysicalKey.Escape);
            await running;
            view.Shell.Settings.Update(settings => settings with { WebFolder = folder });
            running = await WebWindow.OpenAsync(view, WebFeature.OpenWeb);
            Interface.Type(view, $"{server.Address}/new.csv");
            FormKeys.Toggle(view, "More options");
            FormKeys.Enter(view, "Address of the manifest", $"{server.Address}/new.csv.manifest");
            Interface.Press(view, PhysicalKey.Enter);
            await running;
            await Assert.That(view.Shell.Sources.Items.Count).IsEqualTo(1);
        });
    }

    /// <summary>Problems stay in the form, and a signature is never shown.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ProblemsStayInTheForm()
    {
        using var directory = new TemporaryDirectory();
        await using var server = new WebServer();
        _ = server.Add("/old.csv", "old");
        await File.WriteAllTextAsync(directory.File(FileName), Content);
        await Interface.RunAsync(async view =>
        {
            var running = await StartAsync(view, directory, $"{server.Address}/old.csv?X-Sig=secret");
            Interface.Press(view, PhysicalKey.Enter);
            await WebWindow.ShowsAsync(view, "Correct the marked field.");
            FormKeys.Enter(view, Manifest, $"{server.Address}/old.csv?X-Sig=other");
            Interface.Press(view, PhysicalKey.Enter);
            await WebWindow.ShowsAsync(view, "The manifest needs an address of its own.");
            FormKeys.Enter(view, Manifest, $"{server.Address}/m?X-Sig=other");
            Interface.Press(view, PhysicalKey.Enter);
            await WebWindow.ShowsAsync(view, $"There is already a file at {server.Address}/old.csv.");
            await Assert.That(FormKeys.Shows(view, "secret")).IsFalse();
            FormKeys.Enter(view, Source, directory.File("missing.csv"));
            Interface.Press(view, PhysicalKey.Enter);
            await WebWindow.ShowsAsync(view, "There is no file at");
            Interface.Press(view, PhysicalKey.Escape);
            await running;
            await Assert.That(WebWindow.Stored(view)).DoesNotContain("secret");
        });
        await Assert.That(server.Files.Count).IsEqualTo(1);
    }

    /// <summary>A database is only published when its file is complete.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IncompleteDatabasesAreRefused()
    {
        using var directory = new TemporaryDirectory();
        await using var server = new WebServer();
        var path = directory.File("shop.dbrx");
        await using (var session = await SourceFactory.OpenDatabaseAsync(path, new NativeOpenOptions { Create = true }, CancellationToken.None))
        {
            await Assert.That(await SessionReader.TextAsync(session, "CREATE TABLE t (id INT); INSERT INTO t VALUES (5); SELECT id FROM t")).IsEqualTo("5");
        }

        await Interface.RunAsync(async view =>
        {
            var running = await StartAsync(view, directory, $"{server.Address}/shop.dbrx");
            FormKeys.Enter(view, Source, path);
            Interface.Press(view, PhysicalKey.Enter);
            await WebWindow.ShowsAsync(view, "The latest changes of shop.dbrx are still in other files.");
            Interface.Press(view, PhysicalKey.Escape);
            await running;
            var opened = (NativeSession)(await view.Shell.Sources.OpenPathAsync(path))!;
            running = await StartAsync(view, directory, $"{server.Address}/shop.dbrx");
            FormKeys.Enter(view, Source, path);
            Interface.Press(view, PhysicalKey.Enter);
            await WebWindow.ShowsAsync(view, "shop.dbrx is open.");
            await Assert.That(server.Files).IsEmpty();
            await NativeMaintenance.BackUpAsync(opened.Store, directory.File(Copy), null, CancellationToken.None);
            FormKeys.Enter(view, Source, directory.File(Copy));
            Interface.Press(view, PhysicalKey.Enter);
            await WebWindow.ShowsAsync(view, Published);
            Interface.Press(view, PhysicalKey.Escape);
            await running;
        });
        await Assert.That(server.Files["/shop.dbrx"].Content.Length).IsEqualTo((int)new FileInfo(directory.File(Copy)).Length);
    }

    /// <summary>A finished export can be published from its report.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExportsCanBePublished()
    {
        using var directory = new TemporaryDirectory();
        await using var server = new WebServer();
        var path = directory.File(FileName);
        await File.WriteAllTextAsync(path, Content);
        await Interface.RunAsync(async view =>
        {
            var report = new FilesReport(view.Shell);
            var running = report.FinishAsync(new([path], 1, Content.Length, []), TimeProvider.System.GetTimestamp(), view.Shell.Inputs);
            await WebWindow.ShowsAsync(view, "Export finished");
            await WebWindow.CheckLayoutAsync(view);
            Interface.Click(view.Shell.Dialogs, "Publish to the web…");
            await WebWindow.ShowsAsync(view, "New address of the file");
            await Assert.That(WebWindow.Text(view, Source)).IsEqualTo(path);
            Interface.Type(view, $"{server.Address}/sales.csv");
            Interface.Press(view, PhysicalKey.Enter);
            await WebWindow.ShowsAsync(view, Published);
            Interface.Press(view, PhysicalKey.Escape);
            await Interface.UntilAsync(() => !FormKeys.Shows(view, Published));
            Interface.Press(view, PhysicalKey.Escape);
            await running;
        });
        await Assert.That(server.Files.ContainsKey("/sales.csv.manifest")).IsTrue();
    }

    /// <summary>Canceling an upload tells that the server may have the file.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CanceledUploadsAreExplained()
    {
        using var directory = new TemporaryDirectory();
        await using var server = new WebServer();
        var arrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        server.Stored = _ =>
        {
            arrived.SetResult();
            return Task.Delay(Timeout.Infinite);
        };
        await File.WriteAllTextAsync(directory.File(FileName), Content);
        await Interface.RunAsync(async view =>
        {
            var running = await StartAsync(view, directory, $"{server.Address}/new.csv");
            Interface.Press(view, PhysicalKey.Enter);
            await arrived.Task;
            Interface.Press(view, PhysicalKey.Escape);
            await WebWindow.ShowsAsync(view, "Canceled. The server may have stored the file already.");
            Interface.Press(view, PhysicalKey.Escape);
            await running;
        });
    }

    /// <summary>Opens the form and enters a file and its address.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="directory">Directory with the file.</param>
    /// <param name="address">New address.</param>
    /// <returns>Completion of the command.</returns>
    private static async Task<Task> StartAsync(MainView view, TemporaryDirectory directory, string address)
    {
        var running = await WebWindow.OpenAsync(view, WebFeature.Publish);
        FormKeys.Enter(view, Source, directory.File(FileName));
        FormKeys.Enter(view, Data, address);
        return running;
    }
}
