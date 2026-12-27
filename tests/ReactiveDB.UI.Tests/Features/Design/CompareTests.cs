// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Features.Design;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Design;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Tests.Features.Tables;
using ReactiveDB.UI.Tests.Shell;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Design;

namespace ReactiveDB.UI.Tests.Features.Design;

/// <summary>Tests the page that compares two structures.</summary>
public sealed class CompareTests
{
    /// <summary>Command that starts the comparison.</summary>
    private const string Command = "compare-structure";

    /// <summary>Text of the button that compares.</summary>
    private const string Compare = "Compare";

    /// <summary>Name of the second source.</summary>
    private const string Archive = "archive";

    /// <summary>Name of the table that differs.</summary>
    private const string People = "people";

    /// <summary>Text of the button that shows the steps.</summary>
    private const string Review = "Review changes…";

    /// <summary>Text of the button that opens the script.</summary>
    private const string Editor = "Open in editor";

    /// <summary>Text of the button that runs the steps.</summary>
    private const string RunAll = "Run all steps";

    /// <summary>Tables of the first database.</summary>
    private const string FirstScript = "CREATE TABLE people(id INTEGER PRIMARY KEY, email VARCHAR(50)); CREATE TABLE visits(id INTEGER PRIMARY KEY);";

    /// <summary>Tables of the second database.</summary>
    private const string SecondScript = "CREATE TABLE people(id INTEGER PRIMARY KEY); CREATE TABLE logs(id INTEGER PRIMARY KEY);";

    /// <summary>Verifies that two databases are compared, reviewed and made equal with the keyboard.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task DatabasesAreMadeEqual() => Interface.RunAsync(static async view =>
    {
        var archive = await OpenAsync(view);
        await DesignWindow.RunAsync(view, Command, view.Shell.Sources.Items[0], null);
        _ = await DesignWindow.DialogAsync(view);
        await DesignWindow.AcceptAsync(view, Compare);
        var list = await ListAsync(view);
        await Assert.That(DesignWindow.Texts(list)).Contains("Add column email, VARCHAR(50)");
        await Assert.That(DesignWindow.Texts(list)).Contains("Only here");
        await Assert.That(DesignWindow.Texts(view)).Contains("Chosen: 2 of 3 tables and views that differ.");

        await Assert.That(DesignWindow.Focused(view)).StartsWith("logs, Only here");

        // The first row is the table that only the archive has. It is deleted only when someone chooses it.
        Interface.Press(view, PhysicalKey.Space);
        await Assert.That(DesignWindow.Texts(view)).Contains("Chosen: 3 of 3 tables and views that differ.");
        await Assert.That(string.Join('\n', LayoutCheck.Problems(view.Shell.Pages.Current!.View))).IsEmpty();
        await Interface.ClickWhenReadyAsync(view, Review);
        var dialog = await DesignWindow.DialogAsync(view);
        await Assert.That(DesignWindow.Texts(dialog)).Contains("Deletes data");
        await Assert.That(DesignWindow.Texts(dialog)).Contains("people: Add column email");
        Interface.Type(view, Archive);
        await DesignWindow.AcceptAsync(view, RunAll);
        await Interface.UntilAsync(() => DesignWindow.Texts(view).Contains("Both structures are the same.", StringComparison.Ordinal));
        await Assert.That(DesignWindow.Columns(await DesignWindow.DescribeAsync(archive, People))).IsEqualTo("id, email");
        await Assert.That(string.Join('\n', LayoutCheck.Problems(view.Shell.Pages.Current!.View))).IsEmpty();
    });

    /// <summary>Verifies that a difference whose choice was taken back is not chosen again after the others were made equal.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ClearedChoicesStayCleared() => Interface.RunAsync(static async view =>
    {
        _ = await OpenAsync(view);
        await DesignWindow.RunAsync(view, Command, view.Shell.Sources.Items[0], null);
        _ = await DesignWindow.DialogAsync(view);
        await DesignWindow.AcceptAsync(view, Compare);
        _ = await ListAsync(view);
        Interface.Press(view, PhysicalKey.ArrowDown);
        Interface.Press(view, PhysicalKey.Space);
        await Assert.That(DesignWindow.Texts(view)).Contains("Chosen: 1 of 3 tables and views that differ.");
        await Interface.ClickWhenReadyAsync(view, Review);
        _ = await DesignWindow.DialogAsync(view);
        await DesignWindow.AcceptAsync(view, RunAll);
        await Interface.UntilAsync(() => DesignWindow.Texts(view).Contains("of 2 tables and views that differ.", StringComparison.Ordinal));
        await Assert.That(DesignWindow.Texts(view)).Contains("Chosen: 0 of 2 tables and views that differ.");
    });

    /// <summary>The selected entry keeps the keyboard when the structures are compared again and other entries appear above it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ComparingAgainKeepsThePlace() => Interface.RunAsync(static async view =>
    {
        var archive = await OpenAsync(view);
        await DesignWindow.RunAsync(view, Command, view.Shell.Sources.Items[0], null);
        _ = await DesignWindow.DialogAsync(view);
        await DesignWindow.AcceptAsync(view, Compare);
        var list = await ListAsync(view);
        Interface.Press(view, PhysicalKey.ArrowDown);
        await Assert.That(DesignWindow.Focused(view)).StartsWith(People);
        _ = await archive.ExecuteAsync("CREATE TABLE books(id INTEGER PRIMARY KEY)", CancellationToken.None);
        Interface.Press(view, PhysicalKey.F5);
        await Interface.UntilAsync(() => DesignWindow.Texts(list).Contains("books", StringComparison.Ordinal));
        await Assert.That(DesignWindow.Focused(view)).StartsWith(People);
    });

    /// <summary>Verifies that the page closes together with either source, and that nothing keeps comparing.</summary>
    /// <param name="closesFirst">Whether the source that the page does not change is closed.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task PagesCloseWithTheirSources(bool closesFirst) => Interface.RunAsync(async view =>
    {
        var archive = await OpenAsync(view);
        await DesignWindow.RunAsync(view, Command, view.Shell.Sources.Items[0], null);
        _ = await DesignWindow.DialogAsync(view);
        await DesignWindow.AcceptAsync(view, Compare);
        _ = await ListAsync(view);
        var closing = view.Shell.Sources.CloseAsync(closesFirst ? view.Shell.Sources.Items[0] : archive);
        await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen);
        await Interface.ClickWhenReadyAsync(Interface.Find<DialogLayer>(view), closesFirst ? "Discard memory" : "Discard archive");
        await Assert.That(await closing).IsTrue();
        await Interface.UntilAsync(() => view.Shell.Pages.Items.Count == 0);
    });

    /// <summary>Verifies that a single open source is not compared with itself, and that the dialog says how to go on.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SingleSourcesAreExplained() => Interface.RunAsync(static async view =>
    {
        var session = await DesignWindow.OpenAsync(view, "CREATE TABLE people(id INTEGER PRIMARY KEY);");
        await DesignWindow.RunAsync(view, Command, session, null);
        var dialog = await DesignWindow.DialogAsync(view);
        await Assert.That(DesignWindow.Texts(dialog)).Contains("Only memory is open. To compare it with another database, open that one first.");
        await Interface.ClickWhenReadyAsync(dialog, Compare);
        await Interface.UntilAsync(() => DesignWindow.Texts(dialog).Contains("This would be compared with itself. Choose something else.", StringComparison.Ordinal));
        Interface.Press(view, PhysicalKey.Escape);
        await Interface.UntilAsync(() => !view.Shell.Dialogs.IsOpen);
        await Assert.That(view.Shell.Pages.Items).DoesNotContain(static page => page is ComparePage);
    });

    /// <summary>Verifies that one table is compared with another, that the direction can change and that the script can be edited.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TablesAreComparedBothWays() => Interface.RunAsync(static async view =>
    {
        _ = await OpenAsync(view);
        var script = string.Empty;
        view.Shell.OpenEditor = (_, sql, _) => script = sql;
        await DesignWindow.RunAsync(view, Command, view.Shell.Sources.Items[0], new(CatalogKind.Table, People, DesignWindow.Schema));
        _ = await DesignWindow.DialogAsync(view);
        await DesignWindow.AcceptAsync(view, Compare);
        _ = await ListAsync(view);
        await Interface.ClickWhenReadyAsync(view, "Swap");
        await Interface.UntilAsync(() => DesignWindow.Texts(view).Contains("Remove column email", StringComparison.Ordinal));
        await Interface.ClickWhenReadyAsync(view, Editor);
        await Interface.UntilAsync(() => script.Length != 0);
        await Assert.That(script).Contains("people DROP COLUMN email");
    });

    /// <summary>Verifies that sources with the same name stay different, and that names have their schema when there are several.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task NamesAreDistinct() => Interface.RunAsync(static async view =>
    {
        _ = await DesignWindow.OpenAsync(view, "CREATE SCHEMA sales; CREATE TABLE people(id INTEGER); CREATE TABLE sales.people(id INTEGER);");
        await view.Shell.Sources.AddAsync(new NativeSession(NativeStore.CreateMemory(null), "memory", "second place"), null);
        await DesignWindow.RunAsync(view, Command, view.Shell.Sources.Items[0], null);
        var dialog = await DesignWindow.DialogAsync(view);
        await Assert.That(DesignWindow.Texts(dialog)).Contains("memory (second place)");
        await DesignWindow.AcceptAsync(view, Compare);
        var list = await ListAsync(view);
        await Assert.That(DesignWindow.Texts(view)).Contains("What has to change in memory (second place) to match memory (memory)");
        await Assert.That(DesignWindow.Texts(list)).Contains("main.people").And.Contains("sales.people");
    });

    /// <summary>Verifies that steps never run on the other database when the direction changes while they are written.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SwappedDirectionsNeedNewSteps() => Interface.RunAsync(static async view =>
    {
        var (_, archive) = await OpenHeldAsync(view);
        var script = string.Empty;
        view.Shell.OpenEditor = (session, sql, _) => script = $"{session.Name}: {sql}";
        foreach (var button in (string[])[Review, Editor])
        {
            await CompareAsync(view);
            var writing = archive.Hold(nameof(ISchemaCatalog.DescribeAsync));
            await Interface.ClickWhenReadyAsync(view, button);
            await Interface.UntilAsync(() => writing.IsReached);
            await Interface.ClickWhenReadyAsync(view, "Swap");
            view.Shell.Work.Report("Waiting.");
            writing.Open();
            await Interface.ReportsAsync(view.Shell.Work, "The direction was swapped in the meantime.");
            await Assert.That((view.Shell.Dialogs.IsOpen, script)).IsEqualTo((false, string.Empty));
            await Assert.That(await view.Shell.Pages.CloseAsync(view.Shell.Pages.Current!)).IsTrue();
        }

        // The other direction can be used as soon as it is compared.
        await CompareAsync(view);
        await Interface.ClickWhenReadyAsync(view, "Swap");
        await Interface.UntilAsync(() => DesignWindow.Texts(view).Contains("Remove column email", StringComparison.Ordinal));
        await Interface.ClickWhenReadyAsync(view, Editor);
        await Interface.UntilAsync(() => script.Length != 0);
        await Assert.That(script).StartsWith("memory: -- Changes memory to match archive");
    });

    /// <summary>Verifies that a choice that changes while the script is written counts, and that nothing runs that was taken back.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ChangedChoicesAreWrittenAgain() => Interface.RunAsync(static async view =>
    {
        var (_, archive) = await OpenHeldAsync(view);
        var script = string.Empty;
        view.Shell.OpenEditor = (_, sql, _) => script = sql;
        await CompareAsync(view);
        var list = await ListAsync(view);
        foreach (var button in (string[])[Review, Editor])
        {
            await Interface.ClickWhenReadyAsync(view, "Choose all");
            var writing = archive.Hold(nameof(ISchemaCatalog.DescribeAsync));
            await Interface.ClickWhenReadyAsync(view, button);
            await Interface.UntilAsync(() => writing.IsReached);

            // The first row is the table that would be deleted.
            list.FocusList();
            Interface.Press(view, PhysicalKey.Space);
            await Assert.That(DesignWindow.Texts(view)).Contains("Chosen: 2 of 3 tables and views that differ.");
            writing.Open();
            await Interface.UntilAsync(() => view.Shell.Dialogs.IsOpen || script.Length != 0);
            var steps = view.Shell.Dialogs.IsOpen ? DesignWindow.Texts(view.Shell.Dialogs) : script;
            await Assert.That(steps).Contains("email").And.DoesNotContain("logs");
            if (!view.Shell.Dialogs.IsOpen)
            {
                continue;
            }

            await Interface.ClickWhenReadyAsync(view.Shell.Dialogs, "Cancel");
            await Interface.UntilAsync(() => !view.Shell.Dialogs.IsOpen);
        }
    });

    /// <summary>Verifies that nothing is shown or run for choices that are all taken back before the window with the steps opens.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ClearedChoicesNeedNoSteps() => Interface.RunAsync(static async view =>
    {
        const string nothing = "There is nothing left to change.";
        var (_, archive) = await OpenHeldAsync(view);
        await CompareAsync(view);
        var writing = archive.Hold(nameof(ISchemaCatalog.DescribeAsync));
        await Interface.ClickWhenReadyAsync(view, Review);
        await Interface.UntilAsync(() => writing.IsReached);
        await Interface.ClickWhenReadyAsync(view, "Choose none");
        writing.Open();
        await Interface.ReportsAsync(view.Shell.Work, nothing);
        await Assert.That(view.Shell.Dialogs.IsOpen).IsFalse();

        // Saving rows takes a while too, in which the choice can change. It changes before that here, so that the order is certain.
        var list = await ListAsync(view);
        list.ChooseAll(true);
        await EnterRowAsync(view, archive, new(CatalogKind.Table, "logs", DesignWindow.Schema), "1");
        view.Shell.Pages.Activate(view.Shell.Pages.Items[0]);
        await Interface.ClickWhenReadyAsync(view, Review);
        var dialog = await DesignWindow.DialogAsync(view);
        await Assert.That(DesignWindow.Texts(dialog)).Contains("Save the changes?");
        list.ChooseAll(false);
        view.Shell.Work.Report("Waiting.");
        await Interface.ClickWhenReadyAsync(dialog, "Save");
        await Interface.ReportsAsync(view.Shell.Work, nothing);
        await Assert.That(view.Shell.Dialogs.IsOpen).IsFalse();
        await Assert.That(DesignWindow.Columns(await DesignWindow.DescribeAsync(archive, People))).IsEqualTo("id");
    });

    /// <summary>The steps take the keyboard when the user has pressed their button again while they were written, and not after another key.</summary>
    /// <param name="again">Whether the button is pressed again.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SecondClickWaitsForTheSteps(bool again) => Interface.RunAsync(async view =>
    {
        var (_, archive) = await OpenHeldAsync(view);
        await CompareAsync(view);
        var writing = archive.Hold(nameof(ISchemaCatalog.DescribeAsync));
        await Interface.ClickWhenReadyAsync(view, Review);
        await Interface.UntilAsync(() => writing.IsReached);

        // Two clicks at once would be a double-click, which is one step.
        Interface.Press(view, again ? PhysicalKey.Space : PhysicalKey.F8);
        writing.Open();
        var dialog = await DesignWindow.DialogAsync(view);
        Dispatcher.UIThread.RunJobs();
        await Assert.That(Interface.Focused(view) is TextBox or Button).IsEqualTo(again);
        await Assert.That(DesignWindow.Texts(dialog)).Contains("people: Add column email");
    });

    /// <summary>A script that is written after the user has gone on to another page opens behind it, and one that is saved is only written for a chosen file.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task LateScriptsLeaveThePage() => Interface.RunAsync(static async view =>
    {
        var (memory, archive) = await OpenHeldAsync(view);
        await CompareAsync(view);
        var writing = archive.Hold(nameof(ISchemaCatalog.DescribeAsync));
        await Interface.ClickWhenReadyAsync(view, "Save script…");
        await Assert.That(view.Shell.Work.Items.Value).IsEmpty();
        await Interface.ClickWhenReadyAsync(view, Editor);
        await Interface.UntilAsync(() => writing.IsReached);
        var page = view.Shell.OpenTable(memory, new(CatalogKind.Table, People, DesignWindow.Schema), SectionIds.Data);
        Interface.Press(view, PhysicalKey.ArrowDown);
        var count = view.Shell.Pages.Items.Count;
        writing.Open();
        await Interface.UntilAsync(() => view.Shell.Pages.Items.Count > count);
        await Assert.That(view.Shell.Pages.Current).IsSameReferenceAs(page);
        await Assert.That(DesignWindow.Texts(view)).Contains("Changes of archive");
    });

    /// <summary>A choice whose click ends after the structures were compared again counts.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task HeldChoiceCounts() => Interface.RunAsync(static async view =>
    {
        var list = DifferenceList.Create();
        _ = view.Shell.Pages.Open("page", () => new FakePage("page") { Content = list });
        list.Show([Missing(People), Missing("logs")]);
        list.UpdateLayout();
        await Assert.That(Names(list)).IsEqualTo("people logs");
        var check = Interface.Find<CheckBox>(list);
        var window = TopLevel.GetTopLevel(view)!;
        var point = check.TranslatePoint(new Rect(check.Bounds.Size).Center, window)!.Value;
        window.MouseDown(point, MouseButton.Left);
        list.Show([Missing("books"), Missing(People), Missing("logs")]);
        window.MouseUp(point, MouseButton.Left);
        await Assert.That(Names(list)).IsEqualTo("books logs");
        await Interface.UntilAsync(() => Interface.Find<ListBox>(list).ItemCount == 1 + 1 + 1);
        list.UpdateLayout();
        await Assert.That(Interface.Find<ListBox>(list).ContainerFromIndex(1)!.FindDescendantOfType<CheckBox>()!.IsChecked).IsFalse();

        static StructureDifference Missing(string name)
        {
            var item = new CatalogItem(CatalogKind.Table, name, DesignWindow.Schema);
            return new(DifferenceKind.Missing, item, new(item, [], [], [], [], []), null);
        }

        static string Names(DifferenceList list)
        {
            var names = new List<string>();
            foreach (var difference in list.Chosen)
            {
                names.Add(difference.Item.Name);
            }

            return string.Join(' ', names);
        }
    });

    /// <summary>Verifies that the changes ask about rows that are not saved, and that rows entered afterwards stay.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task UnsavedRowsSurviveTheChanges() => Interface.RunAsync(static async view =>
    {
        var (_, archive) = await OpenHeldAsync(view);
        var logs = new CatalogItem(CatalogKind.Table, "logs", DesignWindow.Schema);
        await EnterRowAsync(view, archive, logs, "1");
        await CompareAsync(view);
        await Interface.ClickWhenReadyAsync(view, Review);
        var dialog = await DesignWindow.DialogAsync(view);
        await Assert.That(DesignWindow.Texts(dialog)).Contains("Save the changes?");
        Interface.Press(view, PhysicalKey.Escape);
        await Interface.UntilAsync(() => !view.Shell.Dialogs.IsOpen);
        await Assert.That((await TablePage.OpenAsync(view, archive, logs)).Section.IsChanged).IsTrue();

        view.Shell.Pages.Activate(view.Shell.Pages.Items[^1]);
        await Interface.ClickWhenReadyAsync(view, Review);
        dialog = await DesignWindow.DialogAsync(view);
        await Interface.ClickWhenReadyAsync(dialog, "Save");
        await Interface.UntilAsync(() => DesignWindow.Texts(view.Shell.Dialogs).Contains("Change archive?", StringComparison.Ordinal));
        var listing = archive.Hold(nameof(ISchemaCatalog.BrowseAsync));
        await Interface.ClickWhenReadyAsync(Interface.Find<DialogLayer>(view), RunAll);
        await Interface.UntilAsync(() => !view.Shell.Dialogs.IsOpen);
        await Interface.UntilAsync(() => listing.IsReached);
        await EnterRowAsync(view, archive, logs, "2");
        listing.Open();
        await Interface.ReportsAsync(view.Shell.Work, "Changed archive.");
        var page = await TablePage.OpenAsync(view, archive, logs);
        await Assert.That(page.Section.IsChanged).IsTrue();
        await page.SaveAsync();
        await Assert.That(await page.ReadAsync("SELECT id FROM logs ORDER BY id")).IsEqualTo("1 2");
        await Assert.That(DesignWindow.Columns(await DesignWindow.DescribeAsync(archive, People))).IsEqualTo("id, email");
    });

    /// <summary>Opens two databases whose requests can be stopped.</summary>
    /// <param name="view">Window content.</param>
    /// <returns>The databases.</returns>
    private static async Task<(HeldSession Memory, HeldSession Archive)> OpenHeldAsync(MainView view) =>
        (await DesignWindow.OpenHeldAsync(view, FirstScript), await DesignWindow.OpenHeldAsync(view, SecondScript, Archive));

    /// <summary>Compares the first database with the second one.</summary>
    /// <param name="view">Window content.</param>
    /// <returns>Completion of the comparison.</returns>
    private static async Task CompareAsync(MainView view)
    {
        await DesignWindow.RunAsync(view, Command, view.Shell.Sources.Items[0], null);
        _ = await DesignWindow.DialogAsync(view);
        await DesignWindow.AcceptAsync(view, Compare);
        _ = await ListAsync(view);
    }

    /// <summary>Enters a row without saving it.</summary>
    /// <param name="view">Window content.</param>
    /// <param name="session">Source.</param>
    /// <param name="item">Table.</param>
    /// <param name="key">Key of the row.</param>
    /// <returns>Completion of the entry.</returns>
    private static async Task EnterRowAsync(MainView view, HeldSession session, CatalogItem item, string key)
    {
        var page = await TablePage.OpenAsync(view, session, item);
        page.Press(PhysicalKey.Insert);
        page.Type(key);
        page.Press(PhysicalKey.Enter);
        await Assert.That(page.Section.IsChanged).IsTrue();
    }

    /// <summary>Opens two databases.</summary>
    /// <param name="view">Window content.</param>
    /// <returns>The second database.</returns>
    private static async Task<NativeSession> OpenAsync(MainView view)
    {
        _ = await DesignWindow.OpenAsync(view, FirstScript);
        var archive = new NativeSession(NativeStore.CreateMemory(null), Archive, Archive);
        _ = await archive.ExecuteAsync(SecondScript, CancellationToken.None);
        await view.Shell.Sources.AddAsync(archive, null);
        return archive;
    }

    /// <summary>Waits for the differences.</summary>
    /// <param name="view">Window content.</param>
    /// <returns>The list.</returns>
    private static async Task<DifferenceList> ListAsync(MainView view)
    {
        await Interface.UntilAsync(() => view.Shell.Pages.Current?.View.FindDescendantOfType<DifferenceList>() is not null);
        return view.Shell.Pages.Current!.View.FindDescendantOfType<DifferenceList>()!;
    }
}
