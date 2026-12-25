// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Input;
using Avalonia.VisualTree;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Features.Design;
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
        Interface.Click(view, "Review changes…");
        var dialog = await DesignWindow.DialogAsync(view);
        await Assert.That(DesignWindow.Texts(dialog)).Contains("Deletes data");
        await Assert.That(DesignWindow.Texts(dialog)).Contains("people: Add column email");
        Interface.Type(view, Archive);
        await DesignWindow.AcceptAsync(view, "Run all steps");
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
        Interface.Click(view, "Review changes…");
        _ = await DesignWindow.DialogAsync(view);
        await DesignWindow.AcceptAsync(view, "Run all steps");
        await Interface.UntilAsync(() => DesignWindow.Texts(view).Contains("of 2 tables and views that differ.", StringComparison.Ordinal));
        await Assert.That(DesignWindow.Texts(view)).Contains("Chosen: 0 of 2 tables and views that differ.");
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
        Interface.Click(Interface.Find<DialogLayer>(view), closesFirst ? "Discard memory" : "Discard archive");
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
        Interface.Click(dialog, Compare);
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
        Interface.Click(view, "Swap");
        await Interface.UntilAsync(() => DesignWindow.Texts(view).Contains("Remove column email", StringComparison.Ordinal));
        Interface.Click(view, "Open in editor");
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

    /// <summary>Opens two databases.</summary>
    /// <param name="view">Window content.</param>
    /// <returns>The second database.</returns>
    private static async Task<NativeSession> OpenAsync(MainView view)
    {
        _ = await DesignWindow.OpenAsync(view, "CREATE TABLE people(id INTEGER PRIMARY KEY, email VARCHAR(50)); CREATE TABLE visits(id INTEGER PRIMARY KEY);");
        var archive = new NativeSession(NativeStore.CreateMemory(null), Archive, Archive);
        _ = await archive.ExecuteAsync("CREATE TABLE people(id INTEGER PRIMARY KEY); CREATE TABLE logs(id INTEGER PRIMARY KEY);", CancellationToken.None);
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
