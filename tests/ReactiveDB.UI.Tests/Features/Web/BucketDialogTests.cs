// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Web;
using ReactiveDB.UI.Features;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Tests.Data.Web;
using ReactiveDB.UI.Tests.Features.Transfer;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Web;

namespace ReactiveDB.UI.Tests.Features.Web;

/// <summary>Opens files of a bucket with real key presses.</summary>
public sealed class BucketDialogTests
{
    /// <summary>Label of the folder in the bucket.</summary>
    private const string Folder = "Folder";

    /// <summary>Label of the pattern.</summary>
    private const string Pattern = "Name pattern";

    /// <summary>Label of the new folder.</summary>
    private const string NewFolder = "Name of the new folder";

    /// <summary>Folder with the files of some months.</summary>
    private const string Sales = "sales 2026";

    /// <summary>Text that is part of a few names.</summary>
    private const string Search = "00012";

    /// <summary>Most rows that can be visible.</summary>
    private const int VisibleRows = 60;

    /// <summary>Files with the same columns are opened as one source, in which they are one table.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FilesOpenAsOneSource()
    {
        using var directory = new TemporaryDirectory();
        await using var server = new WebServer();
        foreach (var month in (string[])["01", "02", "03"])
        {
            _ = server.Add($"{WebServer.BucketPath}/{Sales}/month={month}/part.csv", $"id,amount\n1,1{month}\n2,2{month}\n");
        }

        _ = server.Add($"{WebServer.BucketPath}/{Sales}/notes.md", "x");
        await Interface.RunAsync(async view =>
        {
            var running = await ListAsync(view, server, directory, $"{Sales}/", "*.csv");
            await WebWindow.CheckLayoutAsync(view);
            await Assert.That(FormKeys.Shows(view, "3 of 3 files checked, 66 bytes in total")).IsTrue();
            await Assert.That(AutomationProperties.GetName(Interface.Focused(view)!)).IsEqualTo("month=01/part.csv, 22 bytes, checked");
            Interface.Press(view, PhysicalKey.Space);
            await Assert.That(AutomationProperties.GetName(Interface.Focused(view)!)).IsEqualTo("month=01/part.csv, 22 bytes, not checked");
            await Assert.That(FormKeys.Shows(view, "2 of 3 files checked, 44 bytes in total")).IsTrue();
            await Assert.That(WebWindow.Text(view, NewFolder)).IsEqualTo(Sales);
            Interface.Press(view, PhysicalKey.Enter);
            await running;
            var session = (FileSession)view.Shell.Sources.Items[^1];
            await Assert.That(await SessionReader.TextAsync(session, "SELECT count(*), count(DISTINCT month), sum(amount) FROM read_csv('**/*.csv', hive_partitioning = true)")).IsEqualTo("4|2|610");
        });
        await Assert.That(File.Exists(directory.File(Path.Combine(Sales, "month=02", "part.csv")))).IsTrue();
        await Assert.That(File.Exists(directory.File(Path.Combine(Sales, "month=01", "part.csv")))).IsFalse();
    }

    /// <summary>Many files start unchecked, can be searched, and the list stays small in memory.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ManyFilesStayFluid()
    {
        using var directory = new TemporaryDirectory();
        await using var server = new WebServer();
        for (var index = 0; index <= BucketListing.MaximumFiles; index++)
        {
            server.Files[$"{WebServer.BucketPath}/part-{index:D6}.csv"] = new("1,2"u8.ToArray(), "\"t\"");
        }

        await Interface.RunAsync(async view =>
        {
            var running = await ListAsync(view, server, directory, string.Empty, "*");
            var files = Interface.Find<BucketView>(view);
            await Assert.That(FormKeys.Shows(view, "At most 10,000 files are shown.")).IsTrue();
            await Assert.That(files.Checked).IsEmpty();
            await WebWindow.CheckLayoutAsync(view);
            await Assert.That(Interface.Find<ListBox>(files).GetRealizedContainers()).Count().IsLessThan(VisibleRows);
            Interface.Press(view, PhysicalKey.Enter);
            await WebWindow.ShowsAsync(view, "Check at least one file.");
            Interface.Click(files, "Check all");
            await Assert.That(FormKeys.Shows(view, "10,000 of 10,000 files checked, 29.3 KiB in total")).IsTrue();
            Interface.Click(files, "Uncheck all");
            _ = FileWindow.Input<TextBox>(files, "Find a file").Focus();
            Interface.Type(view, Search);
            await Assert.That(files.Shown).All(static file => file.Name.Contains(Search, StringComparison.Ordinal));
            Interface.Click(files, "Check all");
            await Assert.That(FormKeys.Shows(view, "11 of 10,000 files checked")).IsTrue();
            Interface.Click(view.Shell.Dialogs, "Back");
            await WebWindow.ShowsAsync(view, "Address of the bucket");
            await Assert.That(WebWindow.Text(view, "Address of the bucket")).IsEqualTo(server.Address + WebServer.BucketPath);
            Interface.Press(view, PhysicalKey.Escape);
            await running;
        });
        await Assert.That(Directory.GetFileSystemEntries(directory.Path)).IsEmpty();
    }

    /// <summary>Problems are explained in the first step, which stays open.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ProblemsStayInTheForm()
    {
        await using var server = new WebServer();
        await Interface.RunAsync(async view =>
        {
            var running = await WebWindow.OpenAsync(view, WebFeature.OpenBucket);
            await WebWindow.CheckLayoutAsync(view);
            await Assert.That(FormKeys.Shows(view, "Private buckets need signed addresses, which this application does not create.")).IsTrue();
            Interface.Type(view, server.Address + WebServer.BucketPath);
            Interface.Press(view, PhysicalKey.Enter);
            await WebWindow.ShowsAsync(view, "There is no file in this bucket that matches *.");
            server.CanRead = false;
            Interface.Press(view, PhysicalKey.Enter);
            await WebWindow.ShowsAsync(view, "The server does not list this bucket for everyone.");
            Interface.Press(view, PhysicalKey.Escape);
            await running;
        });
    }

    /// <summary>When some files fail, the user decides whether the others are opened.</summary>
    /// <param name="keeps">Whether the others are opened.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task FailuresAreAsked(bool keeps)
    {
        using var directory = new TemporaryDirectory();
        await using var server = new WebServer();
        foreach (var name in (string[])["a", "b", "c"])
        {
            _ = server.Add($"{WebServer.BucketPath}/{name}.csv", "id\n1\n");
        }

        await Interface.RunAsync(async view =>
        {
            var running = await ListAsync(view, server, directory, string.Empty, "*");
            _ = server.Files.TryRemove($"{WebServer.BucketPath}/b.csv", out _);
            Interface.Press(view, PhysicalKey.Enter);
            await WebWindow.ShowsAsync(view, "1 of 3 files could not be downloaded");
            await WebWindow.CheckLayoutAsync(view);
            await Assert.That(FormKeys.Shows(view, "b.csv: There is no file at this address.")).IsTrue();
            Interface.Click(view.Shell.Dialogs, keeps ? "Open the other 2 files" : "Cancel");
            await running;
            await Assert.That(view.Shell.Sources.Items.Count).IsEqualTo(keeps ? 1 : 0);
        });
        await Assert.That(Directory.GetFileSystemEntries(directory.Path).Length).IsEqualTo(keeps ? 1 : 0);
    }

    /// <summary>Fills in the first step.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="server">Server.</param>
    /// <param name="directory">Local folder.</param>
    /// <param name="folder">Folder in the bucket.</param>
    /// <param name="pattern">Pattern.</param>
    /// <returns>Completion of the command. The files are listed.</returns>
    private static async Task<Task> ListAsync(MainView view, WebServer server, TemporaryDirectory directory, string folder, string pattern)
    {
        view.Shell.Settings.Update(settings => settings with { WebFolder = directory.Path });
        var running = await WebWindow.OpenAsync(view, WebFeature.OpenBucket);
        Interface.Type(view, server.Address + WebServer.BucketPath);
        FormKeys.Enter(view, Folder, folder);
        FormKeys.Enter(view, Pattern, pattern);
        Interface.Press(view, PhysicalKey.Enter);
        await WebWindow.ShowsAsync(view, NewFolder);
        return running;
    }
}
