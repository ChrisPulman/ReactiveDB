// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Data.Admin;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Tests.Features.Admin;
using ReactiveDB.UI.Tests.Features.Design;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Admin;

namespace ReactiveDB.UI.Tests.Views.Admin;

/// <summary>Works with the rows of an administration list while it is read again and again.</summary>
public sealed class ReportRefreshTests
{
    /// <summary>Identity and title of the list.</summary>
    private const string Probe = "Probe";

    /// <summary>Second list.</summary>
    private const string Another = "Probe 2";

    /// <summary>Button that acts on a row.</summary>
    private const string End = "End";

    /// <summary>Failure of a read.</summary>
    private const string Failure = "no answer";

    /// <summary>Text of a list without rows.</summary>
    private const string Nothing = "Nothing to show.";

    /// <summary>Row that the user selects.</summary>
    private const string Second = "two";

    /// <summary>Rows of the first read.</summary>
    private static readonly object?[][] Rows = [["one", 1], [Second, 1], ["three", 1]];

    /// <summary>A read that fails or finds nothing takes neither the selected row nor the keyboard, and gives the actions to no other row.</summary>
    /// <param name="isFailing">Whether the read in the middle fails.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SelectedRowsReturn(bool isFailing) => RunAsync(1, async (view, lists, read) =>
    {
        lists.Grid.Select(1, 0);
        Interface.Focus(lists.Grid);
        await read(isFailing ? null : []);
        await Assert.That(DesignWindow.Texts(lists.View)).Contains(isFailing ? Failure : Nothing);
        await Assert.That(FocusFinder.IsWithin(lists.Grid)).IsTrue();
        await Assert.That(Button(lists, End).IsEnabled).IsEqualTo(isFailing);
        await read(Rows);
        await Assert.That((lists.Rows[lists.Grid.Current!.Value.Row].Values[0], Button(lists, End).IsEnabled)).IsEqualTo((Second, true));
        await Assert.That(DesignWindow.Texts(lists.View)).DoesNotContain(isFailing ? Failure : Nothing);
        Interface.Press(view, PhysicalKey.ArrowDown);
        await Assert.That(lists.Grid.Current?.Row).IsEqualTo(1 + 1);
    });

    /// <summary>A row that is missing after a read without an answer leaves nothing selected, so that no action is meant for the first row.</summary>
    /// <param name="isFailing">Whether the read in the middle fails.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task MissingRowsGiveNothingAway(bool isFailing) => RunAsync(1, async (view, lists, read) =>
    {
        lists.Grid.Select(1, 0);
        var button = Button(lists, End);
        await Assert.That(button.Focus()).IsTrue();
        await read(isFailing ? null : []);
        await read([Rows[0], Rows[^1]]);
        await Assert.That((lists.Grid.Current, button.IsEnabled)).IsEqualTo((null, false));

        // The button has no use any more, so the keyboard goes back to the rows.
        await Assert.That(FocusFinder.IsWithin(lists.Grid)).IsTrue();
        Interface.Press(view, PhysicalKey.ArrowDown);
        await Assert.That(button.IsEnabled).IsTrue();
    });

    /// <summary>A row that disappeared while others stayed leaves nothing selected, also when the list had no rows in between.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task EmptyListsGiveNothingAway() => RunAsync(1, static async (_, lists, read) =>
    {
        lists.Grid.Select(1, 0);
        await read([Rows[0], Rows[^1]]);
        await Assert.That((lists.Grid.Current, Button(lists, End).IsEnabled)).IsEqualTo((null, false));
        await read([]);
        await read([Rows[0], Rows[^1]]);
        await Assert.That((lists.Grid.Current, Button(lists, End).IsEnabled)).IsEqualTo((null, false));
    });

    /// <summary>The first row that appears in a list that had none is selected, so that its actions can be used at once.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FirstRowsAreSelected() => RunAsync(1 + 1, static async (_, lists, read) =>
    {
        await read([]);
        lists.Select(Another);
        await Interface.UntilAsync(() => !lists.IsLoading);
        await Assert.That(Button(lists, End).IsEnabled).IsFalse();
        await read(Rows);
        await Assert.That((lists.Grid.Current?.Row, Button(lists, End).IsEnabled)).IsEqualTo((0, true));
    });

    /// <summary>A list that cannot be read shows no rows of the list before, also while the grid has the keyboard.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FailedListsShowNoOtherRows() => RunAsync(1 + 1, static async (view, lists, read) =>
    {
        Interface.Focus(lists.Grid);
        await read(null);
        await Assert.That(lists.Grid.Source!.Count).IsEqualTo(Rows.Length);
        lists.Select(Another);
        await Interface.UntilAsync(() => !lists.IsLoading);
        await Assert.That(DesignWindow.Texts(lists.View)).Contains(Failure);
        await Assert.That(lists.Grid.Source!.Count).IsEqualTo(0);
        await read(Rows);
        await Assert.That((lists.Grid.Source!.Count, FocusFinder.IsWithin(lists.Grid))).IsEqualTo((Rows.Length, true));
        Interface.Press(view, PhysicalKey.ArrowDown);
        await Assert.That(lists.Grid.Current?.Row).IsEqualTo(1);
    });

    /// <summary>The rows of the last read stay below a failure, and the filter still works.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RowsStayBelowAFailure() => RunAsync(1, static async (view, lists, read) =>
    {
        await read(null);
        await Assert.That((lists.Rows.Count, lists.Grid.IsEffectivelyVisible)).IsEqualTo((Rows.Length, true));
        Interface.Find<TextBox>(lists.View, static box => AutomationProperties.GetName(box) == "Filter").Text = Second;
        await Interface.UntilAsync(() => lists.Rows.Count == 1);
        await Assert.That(lists.Rows[0].Values[0]).IsEqualTo(Second);
        await Assert.That(DesignWindow.Texts(lists.View)).Contains(Failure);
        await Assert.That(string.Join('\n', LayoutCheck.Problems(lists.View))).IsEmpty();
        await Assert.That(view.Shell.Work.Latest.Value.IsError).IsFalse();
    });

    /// <summary>Of several rows with the same key, the current one stays current, also when its other values change.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RowsWithOneKeyKeepTheirPlace() => RunAsync(1, static async (_, lists, read) =>
    {
        const int third = 2;
        object?[][] locks = [["7", "a"], ["7", "b"], ["7", "c"], ["8", "a"]];
        await read(locks);
        lists.Grid.Select(third, 0);
        await read([.. locks]);
        await Assert.That(lists.Grid.Current?.Row).IsEqualTo(third);
        await read([locks[0], locks[1], ["7", "granted"], locks[^1]]);
        await Assert.That(lists.Grid.Current?.Row).IsEqualTo(third);
        await read([["6", "a"], ["7", "granted"], locks[0], locks[1], locks[^1]]);
        await Assert.That(lists.Grid.Current?.Row).IsEqualTo(1);
    });

    /// <summary>The menu of a row acts on this row, also when the list is read again while the menu is open.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task MenusKeepTheirRow() => RunAsync(1, static async (view, lists, read) =>
    {
        lists.Grid.Select(1, 0);
        var menu = Interface.Find<GridPanel>(lists.View).Commands!(new(GridTargetKind.Cell, 1, 0, lists.Grid.Range));
        await read([Rows[0], Rows[^1]]);
        ((MenuItem)menu[0]).RaiseEvent(new(MenuItem.ClickEvent));
        await Interface.ReportsAsync(view.Shell.Work, $"Ended {Second}.");
    });

    /// <summary>The selector of the lists keeps the keyboard, so that every press of an arrow key shows the next list.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SelectorKeepsTheKeyboard() => RunAsync(1 + 1 + 1, static async (view, lists, _) =>
    {
        var selector = Interface.Find<ComboBox>(lists.View, static box => AutomationProperties.GetName(box) == "List");
        await Assert.That(selector.Focus()).IsTrue();
        Interface.Press(view, PhysicalKey.ArrowDown);
        await Assert.That(lists.Current).IsEqualTo($"{Probe} 2");
        Interface.Press(view, PhysicalKey.ArrowDown);
        await Assert.That(lists.Current).IsEqualTo($"{Probe} 3");
        await Assert.That(FocusFinder.IsWithin(selector)).IsTrue();
    });

    /// <summary>Opens lists whose answers a test decides, and reads the first rows.</summary>
    /// <param name="count">Number of lists.</param>
    /// <param name="check">Check. Its last argument reads the list again with these rows, or with a failure without rows.</param>
    /// <returns>Completion of the check.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Task RunAsync(int count, Func<MainView, ReportSection, Func<object?[][]?, Task>, Task> check) => Interface.RunWithFilesAsync(async (view, directory) =>
    {
        var answer = Rows;
        var reads = 0;
        var session = await AdminPage.CreateAsync(view.Shell, directory.File("shop.dbrx"));
        var end = new AdminAction(End, "Ends the selected one", static target =>
        {
            target.Shell.Work.Report($"Ended {target.Row.Values[0]}.");
            return Task.CompletedTask;
        });
        var reports = new List<AdminReport>(count);
        for (var number = 1; number <= count; number++)
        {
            reports.Add(new($"{Probe} {number}", $"{Probe} {number}", "Answers as the test wants.", (_, _) =>
            {
                _ = Interlocked.Increment(ref reads);
                return Volatile.Read(ref answer) is { } rows
                    ? Task.FromResult(new AdminTable([new("Name"), new("Value")], rows))
                    : Task.FromException<AdminTable>(new InputException(Failure));
            }) { Actions = [end] });
        }

        view.Shell.SourceSections.Add(new(Probe, Probe, int.MaxValue, static target => target.Session is not null, context => ReportSection.Create(context, reports)));
        var lists = await AdminPage.OpenAsync(view, session, Probe);
        await Interface.UntilAsync(() => !lists.IsLoading && lists.Rows.Count == Rows.Length);
        view.UpdateLayout();
        await check(view, lists, async rows =>
        {
            var before = Volatile.Read(ref reads);
            Volatile.Write(ref answer, rows);
            lists.Refresh();
            await Interface.UntilAsync(() => Volatile.Read(ref reads) > before && !lists.IsLoading);
        });
    });

    /// <summary>Finds a button of the list.</summary>
    /// <param name="lists">Lists.</param>
    /// <param name="name">Text.</param>
    /// <returns>The button.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static Button Button(ReportSection lists, string name) => Interface.Find<Button>(lists.View, button => Interface.NameOf(button) == name);
}
