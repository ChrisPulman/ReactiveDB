// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Stored;
using ReactiveDB.UI.Features.Queries;
using ReactiveDB.UI.Tests.Views;

namespace ReactiveDB.UI.Tests.Features.Queries;

/// <summary>Checks SQL files, named queries, the history and the arrangement of SQL.</summary>
public sealed class QueryStoreTests
{
    /// <summary>Script that fills a table.</summary>
    private const string Items = "CREATE TABLE items(id INTEGER, name TEXT); INSERT INTO items VALUES (1, 'a'), (2, 'b'), (3, 'c');";

    /// <summary>Text of a file.</summary>
    private const string Stored = "SELECT 1";

    /// <summary>Text after a change.</summary>
    private const string Changed = "SELECT 2";

    /// <summary>Text after another change.</summary>
    private const string Newest = "SELECT 3";

    /// <summary>A dropped file opens in an editor, and Control+S writes it with its line endings.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FileIsOpenedAndSaved()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("report.sql");
        await File.WriteAllTextAsync(path, "SELECT count(*)\r\nFROM items");
        await QueryWindow.RunAsync(Items, async window =>
        {
            await window.Shell.Sources.OpenPathsAsync([path]);
            var page = (QueryPage)window.Shell.Pages.Current!;
            await Assert.That(page.Title.Value.Text).IsEqualTo("report.sql");
            await Assert.That(page.Title.Value.IsChanged).IsFalse();
            page.Focus();
            Interface.Press(window.View, PhysicalKey.End, RawInputModifiers.Control);
            Interface.Type(window.View, " WHERE id > 1");
            await Assert.That(page.Title.Value.IsChanged).IsTrue();

            Interface.Press(window.View, PhysicalKey.S, RawInputModifiers.Control);
            await Interface.UntilAsync(() => !page.Title.Value.IsChanged);
            await Assert.That(await File.ReadAllTextAsync(path)).IsEqualTo("SELECT count(*)\r\nFROM items WHERE id > 1");

            // Another program changes the file, so that saving asks first.
            File.SetLastWriteTimeUtc(path, DateTime.UnixEpoch);
            Interface.Type(window.View, "0");
            Interface.Press(window.View, PhysicalKey.S, RawInputModifiers.Control);
            await window.AnswerAsync("Replace file");
            await Interface.UntilAsync(() => !page.Title.Value.IsChanged);
            await Assert.That((await File.ReadAllTextAsync(path)).EndsWith("> 10", StringComparison.Ordinal)).IsTrue();

            // Opening it again shows the same page.
            await window.Shell.Sources.OpenPathsAsync([path]);
            await Assert.That(window.Shell.Pages.Current).IsSameReferenceAs(page);
        });
    }

    /// <summary>A script opens without any source in a new database in memory.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FileOpensWithoutSource()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("new.sql");
        await File.WriteAllTextAsync(path, "SELECT 42");
        await Interface.RunAsync(async view =>
        {
            await view.Shell.Sources.OpenPathsAsync([path]);
            var page = (QueryPage)view.Shell.Pages.Current!;
            page.Focus();
            Interface.Press(view, PhysicalKey.F5);
            await Interface.UntilAsync(() => page.Query.Current?.Rows is { Count: 1 });
        });
    }

    /// <summary>A closing editor offers to save its file.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ClosingOffersToSave()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("close.sql");
        await File.WriteAllTextAsync(path, Stored);
        await QueryWindow.RunAsync(Items, async window =>
        {
            await window.Shell.Sources.OpenPathsAsync([path]);
            var page = (QueryPage)window.Shell.Pages.Current!;
            page.Sql = Changed;
            var closing = window.Shell.Pages.CloseAsync(page);
            await window.AnswerAsync("Save");
            await Assert.That(await closing).IsTrue();
            await Assert.That(await File.ReadAllTextAsync(path)).IsEqualTo(Changed);
        });
    }

    /// <summary>A closing editor stays open when its text changes while the file is saved.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ClosingKeepsTextTypedDuringTheSave()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("late.sql");
        await File.WriteAllTextAsync(path, Stored);
        await QueryWindow.RunAsync(Items, async window =>
        {
            await window.Shell.Sources.OpenPathsAsync([path]);
            var page = (QueryPage)window.Shell.Pages.Current!;
            var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var save = page.Save!;
            page.Save = async editor =>
            {
                var isSaved = await save(editor);
                await release.Task;
                return isSaved;
            };
            page.Sql = Changed;
            var closing = window.Shell.Pages.CloseAsync(page);
            await window.AnswerAsync("Save");
            await Interface.UntilAsync(() => !page.Title.Value.IsChanged);
            page.Sql = Newest;
            release.SetResult();
            await Assert.That(await closing).IsFalse();
            await Assert.That(window.Shell.Pages.Current).IsSameReferenceAs(page);
            await Assert.That(page.Sql).IsEqualTo(Newest);
            await Assert.That(window.Shell.Work.Latest.Value.Text).IsEqualTo("late.sql was changed while it was saved, so it stays open.");
        });
    }

    /// <summary>A second save waits for the first one, so that the file keeps the newest text and no question about the own change appears.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SavesFollowEachOther()
    {
        using var directory = new TemporaryDirectory();
        var path = directory.File("twice.sql");
        await File.WriteAllTextAsync(path, Stored);
        await QueryWindow.RunAsync(Items, async window =>
        {
            await window.Shell.Sources.OpenPathsAsync([path]);
            var page = (QueryPage)window.Shell.Pages.Current!;

            // The question about the change of another program holds the first save.
            File.SetLastWriteTimeUtc(path, DateTime.UnixEpoch);
            page.Sql = Changed;
            var first = page.Save!(page);
            await Interface.UntilAsync(() => window.Shell.Dialogs.IsOpen);
            page.Sql = Newest;
            var second = page.Save(page);
            Interface.Click(window.Shell.Dialogs, "Replace file");
            await Interface.UntilAsync(() => first.IsCompleted && second.IsCompleted);
            await Assert.That(await first && await second).IsTrue();
            await Assert.That(window.Shell.Dialogs.IsOpen).IsFalse();
            await Assert.That(page.Title.Value.IsChanged).IsFalse();
            await Assert.That(await File.ReadAllTextAsync(path)).IsEqualTo(Newest);
        });
    }

    /// <summary>A named query keeps its parameters and runs with one click from the start page.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task NamedQueryRuns() => QueryWindow.RunAsync(Items, static async window =>
    {
        window.Press("SELECT name FROM items WHERE id = $id", PhysicalKey.F5);
        await Interface.UntilAsync(() => window.Shell.Dialogs.IsOpen);
        Interface.Find<TextBox>(window.Shell.Dialogs).Text = "2";
        await window.AnswerAsync("Run");
        _ = await window.FinishAsync();

        var saving = window.Shell.Commands.RunAsync("save-query");
        await Interface.UntilAsync(() => window.Shell.Dialogs.IsOpen);
        Interface.Find<TextBox>(window.Shell.Dialogs).Text = "One name";
        Interface.Find<ComboBox>(window.Shell.Dialogs).Text = "Checks";
        await window.AnswerAsync("Save query");
        await saving;
        await Assert.That(window.Page.Title.Value).IsEqualTo(new("One name", window.Page.Session.Name));
        await Assert.That(await window.Shell.Pages.CloseAsync(window.Page)).IsTrue();

        foreach (var page in (UI.Shell.IPage[])[.. window.Shell.Pages.Items])
        {
            _ = await window.Shell.Pages.CloseAsync(page);
        }

        Dispatcher.UIThread.RunJobs();
        Interface.Click(window.View, $"Run Checks/One name on {window.Page.Session.Name}");
        await window.AnswerAsync("Run");
        var opened = (QueryPage)window.Shell.Pages.Current!;
        await Interface.UntilAsync(() => opened.Query.Current?.Rows is { Count: 1 });
        await Assert.That(opened.Query.Current!.Rows!.Cell(0, 0)).IsEqualTo("b");
        await Assert.That(Entry(window, "Run Checks/One name")).IsTrue();
    });

    /// <summary>The history contains scripts with their outcome, but no passwords, and opens them again.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task HistoryOpensScripts() => QueryWindow.RunAsync(Items, static async window =>
    {
        _ = await window.ExecuteAsync("SELECT * FROM items");
        _ = await window.ExecuteAsync("SELECT * FROM missing");
        _ = await window.ExecuteAsync("CREATE USER bob PASSWORD 'hidden'");
        window.Page.Focus();
        Interface.Press(window.View, PhysicalKey.H, RawInputModifiers.Control | RawInputModifiers.Shift);
        await Interface.UntilAsync(() => window.Shows("2 scripts"));
        await Assert.That(window.Shows("failed")).IsTrue();
        await Assert.That(window.Shows("3 rows")).IsTrue();
        await Assert.That(LayoutCheck.Problems(window.Shell.Dialogs)).IsEmpty();
        Interface.Type(window.View, "items");
        await Interface.UntilAsync(() => window.Shows("1 script"));
        Interface.Press(window.View, PhysicalKey.Enter);
        await Interface.UntilAsync(() => !ReferenceEquals(window.Shell.Pages.Current, window.Page));
        await Assert.That(((QueryPage)window.Shell.Pages.Current!).Sql).IsEqualTo("SELECT * FROM items");
    });

    /// <summary>A script that ends while the history is open moves the others. The selected one stays selected with the keyboard, so that the button removes this one and not its neighbor.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task HistoryKeepsTheSelectedScript() => QueryWindow.RunAsync(Items, static async window =>
    {
        const string later = "SELECT 4";
        _ = await window.ExecuteAsync(Stored);
        _ = await window.ExecuteAsync(Changed);
        _ = await window.ExecuteAsync(Newest);
        Interface.Press(window.View, PhysicalKey.H, RawInputModifiers.Control | RawInputModifiers.Shift);
        await Interface.UntilAsync(() => window.Shows("3 scripts"));
        var list = Interface.Find<ListBox>(window.Shell.Dialogs);
        Interface.Press(window.View, PhysicalKey.ArrowDown);
        Interface.Focus(list.ContainerFromIndex(1)!);
        await Assert.That((list.SelectedItem as HistoryEntry)?.Sql).IsEqualTo(Changed);

        window.Page.Sql = later;
        window.Query.RunAll();
        await Interface.UntilAsync(() => window.Shows("4 scripts"));
        await Assert.That((list.SelectedItem as HistoryEntry)?.Sql).IsEqualTo(Changed);
        await Assert.That(Interface.Focused(window.View)).IsSameReferenceAs(list.ContainerFromIndex(1 + 1));

        Interface.Click(window.Shell.Dialogs, "Remove");
        await Interface.UntilAsync(() => window.Shows("3 scripts"));
        await Assert.That(Scripts(list)).IsEqualTo($"{later}, {Newest}, {Stored}");
        await Assert.That((list.SelectedItem as HistoryEntry)?.Sql).IsEqualTo(Stored);
        Interface.Press(window.View, PhysicalKey.Escape);
    });

    /// <summary>A saved query with a new name moves in the list and stays selected, so that the button runs this one.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RenamedQueryStaysSelected() => QueryWindow.RunAsync(Items, static async window =>
    {
        await SaveAsync(window, "Alpha", Changed);
        await SaveAsync(window, "Middle", Newest);
        _ = window.Shell.Commands.RunAsync("saved-queries");
        await Interface.UntilAsync(() => window.Shows("2 queries"));
        var list = Interface.Find<ListBox>(window.Shell.Dialogs);
        Interface.Click(window.Shell.Dialogs, "Rename…");
        await Interface.UntilAsync(() => window.Shows("Rename Alpha"));
        Interface.Find<TextBox>(window.Shell.Dialogs, static box => box.Text == "Alpha").Text = "Zeta";
        Interface.Click(window.Shell.Dialogs, "Rename");
        await Interface.UntilAsync(() => list.Items is [_, SavedQuery { Name: "Zeta" }]);
        await Interface.UntilAsync(() => list.SelectedItem is not null);
        await Assert.That((list.SelectedItem as SavedQuery)?.Name).IsEqualTo("Zeta");

        Interface.Click(window.Shell.Dialogs, "Run");
        await Interface.UntilAsync(() => !ReferenceEquals(window.Shell.Pages.Current, window.Page));
        await Assert.That(((QueryPage)window.Shell.Pages.Current!).Sql).IsEqualTo(Changed);
    });

    /// <summary>The history does not call a script failed that the user stopped.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task HistoryTellsCanceledScripts() => QueryWindow.RunAsync(Items, static async window =>
    {
        window.Press("SELECT sum(a.range * b.range) FROM range(1000000) a, range(1000000) b", PhysicalKey.F5);
        await Interface.UntilAsync(() => window.Shows("Running"));
        Interface.Click(window.View, "Cancel");
        _ = await window.FinishAsync();
        Interface.Press(window.View, PhysicalKey.H, RawInputModifiers.Control | RawInputModifiers.Shift);
        await Interface.UntilAsync(() => window.Shows("1 script"));
        await Assert.That(window.Shows("· canceled")).IsTrue();
        await Assert.That(window.Shows("failed")).IsFalse();
    });

    /// <summary>The history shows the whole name of a source, and does not take an underscore as the mark of an access key.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task HistoryShowsUnderscores() => Interface.RunWithFilesAsync(static async (view, directory) =>
    {
        const string name = "shop_2026.db";
        const string only = $"Only {name}";
        var session = await SourceFactory.OpenSqliteAsync(directory.File(name), true, CancellationToken.None);
        await view.Shell.Sources.AddAsync(session, null);
        view.Shell.OpenEditor!(session, string.Empty, null);
        view.Shell.Pages.Current!.Focus();
        Interface.Press(view, PhysicalKey.H, RawInputModifiers.Control | RawInputModifiers.Shift);
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        var line = Interface.Find<TextBlock>(view.Shell.Dialogs, static text => text.Text == only).TextLayout.TextLines[0];

        // The end of the paragraph counts as one letter.
        await Assert.That(line.Length - 1).IsEqualTo(only.Length);
        Interface.Press(view, PhysicalKey.Escape);
    });

    /// <summary>The shortcut arranges the script, keeps the caret at its word and can be undone.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ShortcutArrangesSql() => QueryWindow.RunAsync(Items, static async window =>
    {
        window.Press("select id,name from items where| id=1", PhysicalKey.F, RawInputModifiers.Alt | RawInputModifiers.Shift);
        await Interface.UntilAsync(() => window.Page.Sql == "select id, name\nfrom items\nwhere id = 1");
        await Assert.That(window.Query.Editor.Buffer.Caret).IsEqualTo(new(1 + 1, "where".Length));
        Interface.Press(window.View, PhysicalKey.Z, RawInputModifiers.Control);
        await Assert.That(window.Page.Sql).IsEqualTo("select id,name from items where id=1");
    });

    /// <summary>Saves a query with a name.</summary>
    /// <param name="window">Application.</param>
    /// <param name="name">Name.</param>
    /// <param name="sql">Query.</param>
    /// <returns>Completion of the save.</returns>
    private static async Task SaveAsync(QueryWindow window, string name, string sql)
    {
        window.Page.Sql = sql;
        var saving = window.Shell.Commands.RunAsync("save-query");
        await Interface.UntilAsync(() => window.Shell.Dialogs.IsOpen);
        Interface.Find<TextBox>(window.Shell.Dialogs).Text = name;
        await window.AnswerAsync("Save query");
        await saving;
    }

    /// <summary>Lists the scripts of the history.</summary>
    /// <param name="list">List.</param>
    /// <returns>The scripts, newest first.</returns>
    private static string Scripts(ListBox list)
    {
        var scripts = new List<string>();
        foreach (var item in list.Items)
        {
            scripts.Add(((HistoryEntry)item!).Sql);
        }

        return string.Join(", ", scripts);
    }

    /// <summary>Reports whether the palette lists a choice.</summary>
    /// <param name="window">Application.</param>
    /// <param name="title">Title.</param>
    /// <returns>Whether it is listed.</returns>
    private static bool Entry(QueryWindow window, string title)
    {
        foreach (var entry in window.Shell.Commands.Entries(window.Shell.Target))
        {
            if (entry.Title == title)
            {
                return true;
            }
        }

        return false;
    }
}
