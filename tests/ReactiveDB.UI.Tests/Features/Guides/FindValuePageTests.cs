// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Specialized;
using Avalonia.Controls;
using Avalonia.Input;
using ReactiveDB.UI.Features.Guides;
using ReactiveDB.UI.State;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Features.Guides;

/// <summary>Finds a value with the keyboard.</summary>
public sealed class FindValuePageTests
{
    /// <summary>City of a shop.</summary>
    private const string City = "Oslo";

    /// <summary>The tables with a value appear in the list, and the rows of the selected one next to it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FindsAValue() => Interface.RunAsync(static async view =>
    {
        _ = await GuidePages.OpenSampleAsync(view);
        var page = await OpenAsync(view);
        Interface.Type(view, City);
        Interface.Press(view, PhysicalKey.Enter);
        await page.Working;
        await Assert.That(page.Matches.Count).IsGreaterThan(0);
        await Assert.That(page.Matches[0].Rows).IsGreaterThan(0);
        await Assert.That(await GuidePages.ReadAsync(page.Answer)).Contains(City);
        Interface.Click(view, "Open in editor");
        await Assert.That(view.Shell.Pages.Current!.Title.Value.Text).Contains(City);
    });

    /// <summary>A value that no table has is reported.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TellsThatNothingWasFound() => Interface.RunAsync(static async view =>
    {
        _ = await GuidePages.OpenSampleAsync(view);
        var page = await OpenAsync(view);
        Interface.Type(view, "no such value");
        Interface.Click(view, "Find");
        await page.Working;
        await Assert.That(page.Matches).IsEmpty();
        await Assert.That(GuidePages.Texts(page.View)).Contains("no such value was not found in");
    });

    /// <summary>A table that is selected while the search still runs keeps its rows when the search ends.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task KeepsTheTableSelectedDuringTheSearch() => Interface.RunAsync(static async view =>
    {
        _ = await GuidePages.OpenSampleAsync(view);
        var page = await OpenAsync(view);
        var list = Interface.Find<ListBox>(page.View);
        var asked = string.Empty;
        OnFirstMatch(page, () =>
        {
            list.SelectedIndex = 0;
            asked = page.Answer.Sql;
        });
        Interface.Type(view, City);
        Interface.Press(view, PhysicalKey.Enter);
        await page.Working;
        await Assert.That(asked).IsNotEmpty();
        await Assert.That(page.Answer.Sql).IsEqualTo(asked);
        await Assert.That(await GuidePages.ReadAsync(page.Answer)).Contains(City);
        await Assert.That(GuidePages.Texts(page.View)).Contains($"{City} was found in");
    });

    /// <summary>Another value with Enter ends the running search and is searched at once.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task AnotherValueReplacesTheSearch() => Interface.RunAsync(static async view =>
    {
        const string other = "no such value";
        _ = await GuidePages.OpenSampleAsync(view);
        var page = await OpenAsync(view);
        var text = Interface.Find<TextBox>(page.View);
        OnFirstMatch(page, () =>
        {
            text.Text = other;
            text.RaiseEvent(new KeyEventArgs { RoutedEvent = InputElement.KeyDownEvent, Key = Key.Enter });
        });
        Interface.Type(view, City);
        Interface.Press(view, PhysicalKey.Enter);
        await page.Working;
        await Assert.That(page.Matches).IsEmpty();
        await Assert.That(GuidePages.Texts(page.View)).Contains($"{other} was not found in");
    });

    /// <summary>Escape stops the search and keeps the tables that were found, and Enter searches the same value again.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task EscapeStopsTheSearch() => Interface.RunAsync(static async view =>
    {
        _ = await GuidePages.OpenSampleAsync(view);
        var page = await OpenAsync(view);
        var isStopped = false;
        OnFirstMatch(page, () => isStopped = page.HandleKey(Key.Escape, KeyModifiers.None));
        Interface.Type(view, City);
        Interface.Press(view, PhysicalKey.Enter);
        await page.Working;
        await Assert.That(isStopped).IsTrue();
        await Assert.That(page.Matches.Count).IsGreaterThan(0);
        await Assert.That(GuidePages.Texts(page.View)).Contains($"The search for {City} was stopped.");
        await Assert.That(view.Shell.Work.Latest.Value.IsError).IsFalse();
        Interface.Focus(Interface.Find<TextBox>(page.View));
        Interface.Press(view, PhysicalKey.Enter);
        await page.Working;
        await Assert.That(GuidePages.Texts(page.View)).Contains($"{City} was found in");
    });

    /// <summary>A table that cannot be read is not counted as searched.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TellsWhatWasNotSearched() => Interface.RunAsync(static async view =>
    {
        await using var scope = await Servers.OpenAsync(Servers.Sqlite);
        const string script = """
            CREATE TABLE first(name TEXT);
            CREATE TABLE broken(id INTEGER); INSERT INTO broken VALUES (-9223372036854775807 - 1); ALTER TABLE broken ADD COLUMN size AS (abs(id))
            """;
        _ = await scope.Session.ExecuteAsync(script, default);
        await view.Shell.Sources.AddAsync(scope.Session, null);
        var page = await OpenAsync(view);
        Interface.Type(view, "x");
        Interface.Click(view, "Find");
        await page.Working;
        await Assert.That(GuidePages.Texts(page.View)).Contains("x was not found in 1 table. 1 table could not be searched.");
    });

    /// <summary>Escape stops the answer and hides the rows of the earlier one, and F5 starts it again.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task StopsAndStartsAgain() => Interface.RunAsync(static async view =>
    {
        _ = await GuidePages.OpenSampleAsync(view);
        var page = await OpenAsync(view);
        Interface.Type(view, City);
        Interface.Press(view, PhysicalKey.Enter);
        await page.Working;
        _ = await GuidePages.ReadAsync(page.Answer);
        page.Answer.Ask("Numbers", "SELECT count(*) FROM range(1000000) AS a, range(1000000) AS b");
        await StopAsync(view, page);
        await Interface.UntilAsync(() => GuidePages.Texts(page.View).Contains("The query was stopped.", StringComparison.Ordinal));
        var first = page.Answer.Current;
        Interface.Press(view, PhysicalKey.F5);
        await StopAsync(view, page);
        await Assert.That(ReferenceEquals(first, page.Answer.Current)).IsFalse();
    });

    /// <summary>The page fits into every window and both themes.</summary>
    /// <param name="width">Window width.</param>
    /// <param name="height">Window height.</param>
    /// <param name="theme">Theme.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodDataSource(typeof(GuideWindows), nameof(GuideWindows.All))]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FitsEveryWindow(int width, int height, string theme) => Interface.RunAsync(
        settings => settings with { Theme = Enum.Parse<ThemeChoice>(theme) },
        async (_, view) =>
        {
            await GuidePages.OpenSampleAsync(view);
            Interface.Resize(view, width, height);
            var page = await OpenAsync(view);
            Interface.Type(view, "an");
            Interface.Press(view, PhysicalKey.Enter);
            await page.Working;
            await GuidePages.AnsweredAsync(page.Answer);
            await GuidePages.CheckLayoutAsync(page.View, "tables");
            await Assert.That(FocusFinder.Focus(Interface.Find<ListBox>(page.View, static list => list.IsEffectivelyVisible))).IsTrue();
            Interface.Press(view, PhysicalKey.Enter);
            await GuidePages.CheckLayoutAsync(page.View, "rows");
        });

    /// <summary>Acts when the first table appears. The search cannot end before, because its end uses the thread of the interface too.</summary>
    /// <param name="page">Page.</param>
    /// <param name="act">What the user does.</param>
    private static void OnFirstMatch(FindValuePage page, Action act)
    {
        var isDone = false;
        ((INotifyCollectionChanged)page.Matches).CollectionChanged += (_, e) =>
        {
            if (isDone || e.Action is not NotifyCollectionChangedAction.Add)
            {
                return;
            }

            isDone = true;
            act();
        };
    }

    /// <summary>Opens the page from the list of tasks.</summary>
    /// <param name="view">Main view.</param>
    /// <returns>The page.</returns>
    private static async Task<FindValuePage> OpenAsync(MainView view)
    {
        await view.Shell.Commands.RunAsync(GuidePages.Tasks);
        Interface.Type(view, "lookup");
        Interface.Press(view, PhysicalKey.Enter);
        return (FindValuePage)view.Shell.Pages.Current!;
    }

    /// <summary>Stops the latest answer with Escape after it has started.</summary>
    /// <param name="view">Main view.</param>
    /// <param name="page">Page.</param>
    /// <returns>Completion when the query is canceled.</returns>
    private static async Task StopAsync(MainView view, FindValuePage page)
    {
        await Interface.UntilAsync(() => page.Answer.Current is { Phase.Value: RunPhase.Running, Sql: var sql } && sql.Contains("range", StringComparison.Ordinal));
        Interface.Press(view, PhysicalKey.Escape);
        await Interface.UntilAsync(() => page.Answer.Current is { Phase.Value: RunPhase.Canceled });
    }
}
