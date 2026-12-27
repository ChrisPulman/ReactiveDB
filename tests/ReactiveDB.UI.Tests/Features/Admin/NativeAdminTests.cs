// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Admin;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Features.Admin;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Admin;

namespace ReactiveDB.UI.Tests.Features.Admin;

/// <summary>Uses the administration of a ReactiveDB database with real keys and buttons.</summary>
public sealed class NativeAdminTests
{
    /// <summary>Name of the database file.</summary>
    private const string Shop = "shop.dbrx";

    /// <summary>Row of the version before the last change.</summary>
    private const int Earlier = 2;

    /// <summary>Height that leaves room for a few rows.</summary>
    private const double SmallestList = 100;

    /// <summary>Two databases and one earlier version of each.</summary>
    private const int Copies = 4;

    /// <summary>Button that writes a backup.</summary>
    private const string BackUp = "Back up";

    /// <summary>Button that removes an index.</summary>
    private const string Remove = "Remove index…";

    /// <summary>Tables of the example.</summary>
    private const int Tables = 2;

    /// <summary>Width of a large window.</summary>
    private const int LargeWidth = 1600;

    /// <summary>Height of a large window.</summary>
    private const int LargeHeight = 900;

    /// <summary>Width at which other columns end.</summary>
    private const double DescriptionWidth = 340;

    /// <summary>The overview shows size, contents and advice, and leads to the lists.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OverviewLeadsToLists()
    {
        using var directory = new TemporaryDirectory();
        await Interface.RunAsync(async view =>
        {
            var session = await AdminPage.CreateAsync(view.Shell, directory.File(Shop));
            var overview = await AdminPage.OverviewAsync(view, session);
            var text = AdminPage.TextOf(overview.View);
            await Assert.That(text).Contains("Used of the 2 GiB limit").And.Contains("1 table without a primary key").And.Contains("items");
            await Assert.That(text).DoesNotContain("Loading");
            await Interface.ClickWhenReadyAsync(overview.View, "Show all: Largest tables");
            await Assert.That(((SectionPageOf(view)).Current as ReportSection)?.Current).IsEqualTo(NativeHealth.TablesReport);
            Interface.Press(view, PhysicalKey.Digit1, (RawInputModifiers)Gestures.SectionModifier);
            await Assert.That(SectionPageOf(view).Current).IsSameReferenceAs(overview);
            await Interface.ClickWhenReadyAsync(overview.View, "Open table items");
            await Interface.UntilAsync(() => view.Shell.Pages.Current?.Title.Value.Text == "items");
        });
    }

    /// <summary>The overview and every list fit into small and large windows in both themes.</summary>
    /// <param name="width">Width of the window.</param>
    /// <param name="height">Height of the window.</param>
    /// <param name="isDark">Whether the dark theme is used.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(640, 420, false)]
    [Arguments(640, 420, true)]
    [Arguments(1024, 700, true)]
    [Arguments(1280, 860, false)]
    [Arguments(1920, 1080, true)]
    public async Task EverythingFits(int width, int height, bool isDark)
    {
        using var directory = new TemporaryDirectory();
        await Interface.RunAsync(settings => settings with { Theme = isDark ? ThemeChoice.Dark : ThemeChoice.Light }, async (_, view) =>
        {
            Interface.Resize(view, width, height);
            var session = await AdminPage.CreateAsync(view.Shell, directory.File(Shop));
            var overview = await AdminPage.OverviewAsync(view, session);
            await Assert.That(string.Join('\n', LayoutCheck.Problems(overview.View))).IsEmpty();
            foreach (var (section, reports) in AdminProfiles.For(view.Shell, session)!.Sections)
            {
                foreach (var report in reports)
                {
                    var lists = await AdminPage.OpenAsync(view, session, section, report.Id);
                    await Assert.That(string.Join('\n', LayoutCheck.Problems(lists.View))).IsEmpty().Because(report.Id);
                    await Assert.That(lists.Rows.Count == 0 || lists.Grid.Bounds.Height > SmallestList).IsTrue().Because(report.Id);
                }
            }
        });
    }

    /// <summary>A list can be filtered and sorted, and Enter shows or opens the selected row.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ListsWorkWithTheKeyboard()
    {
        using var directory = new TemporaryDirectory();
        await Interface.RunAsync(async view =>
        {
            var session = await AdminPage.CreateAsync(view.Shell, directory.File(Shop));
            var lists = await AdminPage.OpenAsync(view, session, AdminSections.Storage);
            await Assert.That(lists.Rows.Count).IsEqualTo(Tables);
            var filter = Interface.Find<TextBox>(lists.View, static box => box.PlaceholderText == "Filter");
            _ = filter.Focus();
            Interface.Type(view, "not");
            await Assert.That(lists.Rows.Count).IsEqualTo(1);
            await Assert.That(lists.Rows[0].Text(AdminNames.Table)).IsEqualTo("notes");
            filter.Text = string.Empty;
            _ = lists.Grid.Focus();
            Interface.Press(view, PhysicalKey.ArrowDown);
            await Interface.ClickWhenReadyAsync(lists.View, "Inspect storage");
            await Interface.UntilAsync(() => lists is { Current: NativeAdmin.SegmentsReport, IsLoading: false });
            await Assert.That(AdminPage.TextOf(lists.View)).Contains("main.notes");
            var choice = Interface.Find<ComboBox>(lists.View, static box => Avalonia.Automation.AutomationProperties.GetName(box) == AdminNames.Table);
            _ = choice.Focus();
            Interface.Press(view, PhysicalKey.ArrowUp);
            await Interface.UntilAsync(() => AdminPage.TextOf(lists.View).Contains("main.items", StringComparison.Ordinal) && !lists.IsLoading);
            await Assert.That(lists.Rows).IsNotEmpty().Because(AdminPage.TextOf(lists.View));
            await Assert.That(lists.Rows[0].Text("Column")).IsEqualTo("id");
        });
    }

    /// <summary>A setting is changed in a form and returns to its default value.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SettingsCanBeChangedAndReset()
    {
        using var directory = new TemporaryDirectory();
        await Interface.RunAsync(async view =>
        {
            var session = await AdminPage.CreateAsync(view.Shell, directory.File(Shop));
            var lists = await AdminPage.OpenAsync(view, session, AdminSections.Settings);
            var setting = 0;
            while (setting < lists.Rows.Count && lists.Rows[setting].Text(AdminNames.Name) != "bignum_max_digits")
            {
                setting++;
            }

            await Assert.That(setting).IsLessThan(lists.Rows.Count);
            lists.Grid.Select(setting, 0);
            _ = lists.Grid.Focus();
            Interface.Press(view, PhysicalKey.Enter);
            await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
            Interface.Press(view, PhysicalKey.A, RawInputModifiers.Control);
            Interface.Type(view, "500");
            Interface.Press(view, PhysicalKey.Enter);
            await Interface.UntilAsync(() => !view.Shell.Dialogs.IsOpen && !lists.IsLoading);
            await Assert.That(lists.Rows[setting].Text(AdminNames.Value)).IsEqualTo("500");
            await Interface.ClickWhenReadyAsync(lists.View, "Reset");
            await Interface.UntilAsync(() => !lists.IsLoading && lists.Rows[setting].Text(AdminNames.Value) == "100000");
        });
    }

    /// <summary>An earlier version is opened read-only, compared with the present one and written to a new file.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EarlierVersionsCanBeUsed()
    {
        using var directory = new TemporaryDirectory();
        await Interface.RunAsync(async view =>
        {
            var shell = view.Shell;
            var session = await AdminPage.CreateAsync(shell, directory.File(Shop));
            _ = await session.ExecuteAsync("DELETE FROM items WHERE id = 1;", CancellationToken.None);
            var lists = await AdminPage.OpenAsync(view, session, AdminSections.Versions, NativeVersions.VersionsReport);
            var present = session.Snapshot.Version;
            await Assert.That(lists.Rows[0].Whole(AdminNames.Version)).IsEqualTo(present);
            _ = lists.Grid.Focus();
            Interface.Press(view, PhysicalKey.ArrowDown);
            Interface.Press(view, PhysicalKey.ArrowDown);
            var earlier = lists.Rows[Earlier].Whole(AdminNames.Version);
            await Interface.ClickWhenReadyAsync(lists.View, "Compare with now");
            await Interface.UntilAsync(() => lists is { Current: NativeVersions.CompareReport, IsLoading: false });
            await Assert.That(lists.Rows[0].Whole(NativeReports.Removed)).IsEqualTo(1);

            lists.Select(NativeVersions.VersionsReport);
            await Interface.UntilAsync(() => !lists.IsLoading);
            _ = lists.Grid.Focus();
            Interface.Press(view, PhysicalKey.ArrowDown);
            Interface.Press(view, PhysicalKey.ArrowDown);
            Interface.Press(view, PhysicalKey.Enter);
            await AdminPage.OpenedAsync(view, 1 + 1);
            var copy = (NativeSession)shell.Sources.Items[1];
            await Assert.That(copy.Name).IsEqualTo($"{session.Name} at version {earlier}");
            await Assert.That(copy.IsReadOnly).IsTrue();
            await Assert.That(copy.Snapshot.Version).IsEqualTo(earlier!.Value);
            var file = copy.Location;
            await Assert.That(await shell.Sources.CloseAsync(copy)).IsTrue();
            await Assert.That(File.Exists(file)).IsFalse();
        });
    }

    /// <summary>Two databases with the same name have earlier versions of their own, and each version opens only once.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EqualNamesDoNotShareVersions()
    {
        using var first = new TemporaryDirectory();
        using var second = new TemporaryDirectory();
        await Interface.RunAsync(async view =>
        {
            var shell = view.Shell;
            foreach (var directory in new[] { first, second })
            {
                var session = await AdminPage.CreateAsync(shell, directory.File(Shop));
                var lists = await AdminPage.OpenAsync(view, session, AdminSections.Versions, NativeVersions.VersionsReport);
                var count = shell.Sources.Items.Count;
                for (var attempt = 0; attempt < 1 + 1; attempt++)
                {
                    _ = shell.OpenSource(session, AdminSections.Versions);
                    await Interface.UntilAsync(() => !lists.IsLoading);
                    lists.Grid.Select(1, 0);
                    await Interface.ClickWhenReadyAsync(lists.View, "Look at this version");
                    await AdminPage.OpenedAsync(view, count + 1);
                }
            }

            await Assert.That(shell.Sources.Items.Count).IsEqualTo(Copies);
        });
    }

    /// <summary>Indexes of a database that is opened for reading are listed without a button that removes them.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReadOnlyIndexesCannotBeRemoved()
    {
        using var directory = new TemporaryDirectory();
        await Interface.RunAsync(async view =>
        {
            var shell = view.Shell;
            var path = directory.File(Shop);
            var writable = await AdminPage.CreateAsync(shell, path);
            _ = await writable.ExecuteAsync("CREATE INDEX ix_name ON items (name); CREATE INDEX ix_same ON items (name);", CancellationToken.None);
            var lists = await AdminPage.OpenAsync(view, writable, AdminSections.Storage, NativeHealth.IndexReport);
            await Assert.That(AdminPage.TextOf(lists.View)).Contains(Remove);
            _ = await shell.Sources.CloseAsync(writable);
            var session = await SourceFactory.OpenDatabaseAsync(path, new NativeOpenOptions { IsReadOnly = true }, CancellationToken.None);
            await shell.Sources.AddAsync(session, null);
            lists = await AdminPage.OpenAsync(view, session, AdminSections.Storage, NativeHealth.IndexReport);
            await Assert.That(lists.Rows.Count).IsEqualTo(1);
            await Assert.That(AdminPage.TextOf(lists.View)).DoesNotContain(Remove);
            lists = await AdminPage.OpenAsync(view, session, AdminSections.Storage, HealthRules.IndexesReport);
            await Assert.That(AdminPage.TextOf(lists.View)).DoesNotContain(Remove);
        });
    }

    /// <summary>A snapshot is taken, compared and released with buttons and keys.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SnapshotsCanBeCompared()
    {
        using var directory = new TemporaryDirectory();
        await Interface.RunAsync(async view =>
        {
            var session = await AdminPage.CreateAsync(view.Shell, directory.File(Shop));
            var lists = await AdminPage.OpenAsync(view, session, AdminSections.Versions, NativeHealth.SnapshotReport);
            await Assert.That(AdminPage.TextOf(lists.View)).Contains("No snapshots.");
            await Interface.ClickWhenReadyAsync(lists.View, "Take snapshot…");
            await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
            Interface.Press(view, PhysicalKey.A, RawInputModifiers.Control);
            Interface.Type(view, "safe");
            Interface.Press(view, PhysicalKey.Enter);
            await Interface.UntilAsync(() => session.Pins.Items.Count == 1 && !lists.IsLoading && lists.Rows.Count == 1);
            _ = await session.ExecuteAsync("INSERT INTO items VALUES (3, 'plum');", CancellationToken.None);
            await Interface.ClickWhenReadyAsync(lists.View, "Compare with now");
            await Interface.UntilAsync(() => lists is { Current: NativeVersions.CompareReport, IsLoading: false });
            await Assert.That(lists.Rows[0].Whole(NativeReports.Added)).IsEqualTo(1);
            lists.Select(NativeHealth.SnapshotReport);
            await Interface.UntilAsync(() => !lists.IsLoading);
            await Interface.ClickWhenReadyAsync(lists.View, "Release");
            await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
            await Interface.ClickWhenReadyAsync(view.Shell.Dialogs, "Release");
            await Interface.UntilAsync(() => session.Pins.Items.Count == 0);
        });
    }

    /// <summary>The comparison tells when there is nothing to compare with, and follows statements that other pages run.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ComparisonFollowsStatements() => Interface.RunAsync(static async view =>
    {
        var session = SourceFactory.CreateMemory(1);
        await view.Shell.Sources.AddAsync(session, null);
        _ = await session.ExecuteAsync("CREATE TABLE items (id INTEGER PRIMARY KEY, name VARCHAR);", CancellationToken.None);
        var lists = await AdminPage.OpenAsync(view, session, AdminSections.Versions, NativeVersions.CompareReport);
        await Assert.That(AdminPage.TextOf(lists.View)).Contains("There is no earlier state to compare with.");
        using var pin = session.Pins.Add("safe", session.Snapshot);
        lists.Refresh();
        await Interface.UntilAsync(() => !lists.IsLoading && AdminPage.TextOf(lists.View).Contains("There is no difference.", StringComparison.Ordinal));

        _ = view.Shell.OpenSource(session, SectionIds.Overview);
        _ = await session.ExecuteAsync("INSERT INTO items VALUES (3, 'plum');", CancellationToken.None);
        _ = view.Shell.OpenSource(session, AdminSections.Versions);
        await Interface.UntilAsync(() => !lists.IsLoading && lists.Rows.Count == 1);
        await Assert.That(lists.Rows[0].Whole(NativeReports.Added)).IsEqualTo(1);
    });

    /// <summary>A snapshot is saved, not restored.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SnapshotIsSavedToFile()
    {
        using var directory = new TemporaryDirectory();
        await Interface.RunAsync(async view =>
        {
            var session = await AdminPage.CreateAsync(view.Shell, directory.File(Shop));
            using var pin = session.Pins.Add("safe", session.Snapshot);
            var lists = await AdminPage.OpenAsync(view, session, AdminSections.Versions, NativeHealth.SnapshotReport);
            await Interface.ClickWhenReadyAsync(lists.View, "Save as…");
            await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
            await Assert.That(AdminPage.TextOf(view.Shell.Dialogs)).Contains("Save snapshot safe");
            await Interface.ClickWhenReadyAsync(view.Shell.Dialogs, "Save");
            await Interface.UntilAsync(() => view.Shell.Sources.Items.Count == 2);
            await Assert.That(view.Shell.Sources.Items[1].Location).StartsWith(directory.Path);
        });
    }

    /// <summary>Column storage counts positions from one and leaves out what the engine does not know.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ColumnStorageIsPlain()
    {
        using var directory = new TemporaryDirectory();
        await Interface.RunAsync(async view =>
        {
            var session = await AdminPage.CreateAsync(view.Shell, directory.File(Shop));
            var lists = await AdminPage.OpenAsync(view, session, AdminSections.Storage, NativeAdmin.SegmentsReport);
            await Assert.That(lists.Rows[0].Text("Position")).IsEqualTo("1");
            await Assert.That(lists.Rows[0].Text("Column")).IsEqualTo("id");
            foreach (var column in lists.Rows[0].Table.Columns)
            {
                var length = 0;
                foreach (var row in lists.Rows)
                {
                    length += row.Text(column.Title).Length;
                }

                await Assert.That(length).IsGreaterThan(0).Because(column.Title);
            }
        });
    }

    /// <summary>The descriptions of settings use the free space of the list.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DescriptionsUseTheFreeSpace()
    {
        using var directory = new TemporaryDirectory();
        await Interface.RunAsync(async view =>
        {
            Interface.Resize(view, LargeWidth, LargeHeight);
            var session = await AdminPage.CreateAsync(view.Shell, directory.File(Shop));
            var lists = await AdminPage.OpenAsync(view, session, AdminSections.Settings);
            view.UpdateLayout();
            var columns = lists.Grid.Columns;
            await Assert.That(columns.Width(columns.Count - 1)).IsGreaterThan(DescriptionWidth);
            await Assert.That(columns.Total).IsLessThanOrEqualTo(lists.Grid.Viewport.Width);
        });
    }

    /// <summary>A backup is written and checked, listed, restored and opened.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BackupsAreWrittenAndRestored()
    {
        using var directory = new TemporaryDirectory();
        await Interface.RunAsync(async view =>
        {
            var shell = view.Shell;
            var session = await AdminPage.CreateAsync(shell, directory.File(Shop));
            var lists = await AdminPage.OpenAsync(view, session, AdminSections.Backups);
            await Assert.That(lists.Current).IsEqualTo(Backups.BackupsReport);
            await Interface.ClickWhenReadyAsync(lists.View, "Back up…");
            await Interface.UntilAsync(() => shell.Dialogs.IsOpen);
            await Interface.ClickWhenReadyAsync(shell.Dialogs, BackUp);
            await Interface.UntilAsync(() => shell.Work.Latest.Value.Text.StartsWith("Backed up to", StringComparison.Ordinal) && !lists.IsLoading && lists.Rows.Count == 1);
            await Assert.That(shell.Work.Latest.Value.Text).EndsWith("The copy has no errors.");
            await Assert.That(shell.Settings.State.Value.BackupFolder).IsEqualTo(directory.Path);
            await Interface.ClickWhenReadyAsync(lists.View, "Restore…");
            await Interface.UntilAsync(() => shell.Dialogs.IsOpen);
            await Interface.ClickWhenReadyAsync(shell.Dialogs, "Restore");
            await Interface.UntilAsync(() => shell.Sources.Items.Count == 2);
            await Assert.That(shell.Sources.Items[1].Name).Contains("-restored");

            // The name of the first copy is taken, so another one is suggested.
            _ = shell.OpenSource(session, AdminSections.Backups);
            await Interface.ClickWhenReadyAsync(lists.View, "Restore…");
            await Interface.UntilAsync(() => shell.Dialogs.IsOpen);
            await Interface.ClickWhenReadyAsync(shell.Dialogs, "Restore");
            await Interface.UntilAsync(() => shell.Sources.Items.Count == Copies - 1);
            await Assert.That(shell.Sources.Items[Copies - 1 - 1].Name).IsNotEqualTo(shell.Sources.Items[1].Name);
        });
    }

    /// <summary>The form of a backup stays open while other work has reserved the database, and writes the backup afterwards.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BackupsWaitForOtherWork()
    {
        using var directory = new TemporaryDirectory();
        await Interface.RunAsync(async view =>
        {
            var shell = view.Shell;
            var session = await AdminPage.CreateAsync(shell, directory.File(Shop));
            var end = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var work = shell.Work.RunAsync(new("Merging the change log", session), async (_, _) =>
            {
                await end.Task;
                return true;
            });
            var written = Backups.WriteAsync(shell, session);
            await Interface.UntilAsync(() => shell.Dialogs.IsOpen);
            await Interface.ClickWhenReadyAsync(shell.Dialogs, BackUp);
            await Interface.UntilAsync(() => written.IsCompleted || AdminPage.TextOf(shell.Dialogs).Contains("or cancel it: Merging the change log.", StringComparison.Ordinal));
            await Assert.That(shell.Dialogs.IsOpen).IsTrue();
            end.SetResult();
            _ = await work;
            await Interface.ClickWhenReadyAsync(shell.Dialogs, BackUp);
            await Assert.That(await written).IsTrue();
        });
    }

    /// <summary>The change log is merged without changing the format, and another format is selected with the keyboard.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ChangeLogIsMergedAndFormatIsConverted()
    {
        using var directory = new TemporaryDirectory();
        await Interface.RunAsync(async view =>
        {
            var shell = view.Shell;
            var session = await AdminPage.CreateAsync(shell, directory.File(Shop));
            var format = await NativeMaintenance.FormatAsync(session.Store, CancellationToken.None);
            await Assert.That((await NativeReports.VersionsAsync(session, CancellationToken.None)).Rows.Length).IsGreaterThan(1);
            var merged = shell.Commands.RunAsync(CommandNames.MergeLog, new(shell, session));
            await Interface.UntilAsync(() => shell.Dialogs.IsOpen);
            await Assert.That(AdminPage.TextOf(shell.Dialogs)).Contains("can no longer be opened or restored");
            await Interface.ClickWhenReadyAsync(shell.Dialogs, "Merge");
            await merged;
            await Assert.That(shell.Work.Latest.Value.Text).IsEqualTo($"The change log of {session.Name} was merged.");

            // Nothing can be lost any more, so nothing is asked.
            await shell.Commands.RunAsync(CommandNames.MergeLog, new(shell, session));
            await Assert.That((await NativeReports.VersionsAsync(session, CancellationToken.None)).Rows.Length).IsEqualTo(1);
            await Assert.That(await NativeMaintenance.FormatAsync(session.Store, CancellationToken.None)).IsEqualTo(format);

            var done = shell.Commands.RunAsync(CommandNames.ConvertFormat, new(shell, session));
            await Interface.UntilAsync(() => shell.Dialogs.IsOpen);
            Interface.Press(view, PhysicalKey.ArrowDown);
            await Interface.ClickWhenReadyAsync(Interface.Find<Button>(shell.Dialogs, static button => button.IsDefault));
            await done;
            var converted = await NativeMaintenance.FormatAsync(session.Store, CancellationToken.None);
            await Assert.That(converted).IsNotEqualTo(format);
            await Assert.That(shell.Work.Latest.Value.Text).IsEqualTo($"{session.Name} now has the format {NativeHealth.FormatName(converted)}.");
            await Assert.That((await NativeReports.TablesAsync(session.Snapshot, CancellationToken.None)).Rows.Length).IsEqualTo(Tables);
        });
    }

    /// <summary>A database in memory is written to a file, which opens with its rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MemoryIsSavedToFile()
    {
        using var directory = new TemporaryDirectory();
        await Interface.RunAsync(async view =>
        {
            var shell = view.Shell;
            var session = SourceFactory.CreateMemory(1);
            _ = await session.ExecuteAsync("CREATE TABLE items (id INTEGER PRIMARY KEY); INSERT INTO items VALUES (1), (2);", CancellationToken.None);
            await shell.Sources.AddAsync(session, null);
            var done = shell.Commands.RunAsync(CommandNames.SaveMemory, new(shell, session));
            await Interface.UntilAsync(() => shell.Dialogs.IsOpen);
            var path = directory.File("saved.dbrx");
            var suggested = Interface.Find<TextBox>(shell.Dialogs).Text!;
            await Assert.That(Path.IsPathRooted(suggested)).IsTrue();
            await Assert.That(Path.GetFileName(suggested)).StartsWith(session.Name);
            Interface.Press(view, PhysicalKey.A, RawInputModifiers.Control);
            Interface.Type(view, Path.ChangeExtension(path, null));
            Interface.Press(view, PhysicalKey.Enter);
            await done;
            await Assert.That(shell.Work.Latest.Value.Text).IsEqualTo($"Saved to {path}");
            await Interface.UntilAsync(() => shell.Sources.Items.Count > 1);
            var saved = (NativeSession)shell.Sources.Items[1];
            var tables = await NativeReports.TablesAsync(saved.Snapshot, CancellationToken.None);
            await Assert.That(tables.Row(0).Whole(AdminNames.Rows)).IsEqualTo(1 + 1);
        });
    }

    /// <summary>Gets the visible page.</summary>
    /// <param name="view">Main view.</param>
    /// <returns>The page.</returns>
    private static SectionPage SectionPageOf(MainView view) => (SectionPage)view.Shell.Pages.Current!;
}
