// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.VisualTree;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Results;
using ReactiveDB.UI.Tests.Data;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Tests.Views;

/// <summary>Checks the results of a script while it runs and after the user changed their order.</summary>
public sealed class ResultViewTests
{
    /// <summary>Script that reads rows.</summary>
    private const string Read = "SELECT id, name FROM items";

    /// <summary>Another script that reads rows.</summary>
    private const string Other = "SELECT id, name FROM others";

    /// <summary>Column names of the prepared rows.</summary>
    private const string Columns = "id,name";

    /// <summary>Unsorted rows.</summary>
    private const string Rows = "2|b;10|a;1|c";

    /// <summary>Names of the unsorted rows.</summary>
    private const string QueryOrder = "b,a,c";

    /// <summary>Names of the rows, sorted by number or in descending order.</summary>
    private const string SortedOrder = "c,b,a";

    /// <summary>Command that sorts with the smallest value first.</summary>
    private const string Ascending = "Sort ascending";

    /// <summary>Command that sorts with the largest value first.</summary>
    private const string Descending = "Sort descending";

    /// <summary>Number of rows whose sorting is noted.</summary>
    private const int ManyRows = 60_000;

    /// <summary>The menu of a column name sorts the shown rows without running the query again, and the order stays when the same query runs again.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SortsShownRows() => EditorWindow.RunAsync(Answer, static async window =>
    {
        await window.ExecuteAsync(Read);
        var grid = window.Editor.Results.Grid;
        await Assert.That(Names(window)).IsEqualTo(QueryOrder);
        Choose(window, Ascending, 0);
        await Assert.That(Names(window)).IsEqualTo(SortedOrder);
        await Assert.That((grid.Sorts[0].Column, grid.Sorts[0].Descending)).IsEqualTo((0, false));
        Choose(window, Descending, 1);
        await Assert.That(Names(window)).IsEqualTo(SortedOrder);
        await Assert.That(window.Session.Channels[0].Limits.Count).IsEqualTo(1);

        window.Press("Run");
        await window.FinishedAsync();
        await Assert.That(Names(window)).IsEqualTo(SortedOrder);
        await Assert.That((grid.Sorts[0].Column, grid.Sorts[0].Descending)).IsEqualTo((1, true));
        Choose(window, "Order of the query", 0);
        await Assert.That(Names(window)).IsEqualTo(QueryOrder);
        await Assert.That(grid.Sorts.Count).IsEqualTo(0);

        Choose(window, Ascending, 0);
        await window.ExecuteAsync(Other);
        await Assert.That(Names(window)).IsEqualTo(QueryOrder);
        await Assert.That(grid.Sorts.Count).IsEqualTo(0);
    });

    /// <summary>A sorting that can take seconds says so, and the note goes away when it ends or when the rows are replaced.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task NotesALongSort() => EditorWindow.RunAsync(static sql => [new(sql, new(Named(), ManyAsync()), 0)], static async window =>
    {
        window.Editor.RowLimit = 0;
        await window.ExecuteAsync(Read);
        Choose(window, Descending, 0);
        await Assert.That(window.Latest).IsEqualTo($"Sorting {ManyRows:N0} rows…");
        await Interface.UntilAsync(() => window.Editor.Results.Grid.Sorts.Count == 1);
        await Assert.That(window.Latest).IsEmpty();

        Choose(window, Ascending, 1);
        await Assert.That(window.Latest).IsNotEmpty();
        await window.ExecuteAsync(Other);
        await Interface.UntilAsync(() => window.Latest.Length == 0);
    });

    /// <summary>Rows that arrive do not move when the query ends, and the earlier results look out of date while nothing arrives.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task KeepsItsPlaceWhileRunning()
    {
        var first = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var last = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await EditorWindow.RunAsync(
            sql => sql is Read ? Answer(sql) : [new(sql, new(Named(), SlowAsync(first.Task, last.Task)), 0)],
            async window =>
            {
                await window.ExecuteAsync(Read);
                var results = window.Editor.Results;
                window.Editor.Sql = Other;
                window.Press("Run");
                await Assert.That(results.Opacity).IsEqualTo(1);
                await Interface.UntilAsync(() => results.Opacity < 1);
                await Assert.That(results.Grid.Source!.Count).IsEqualTo(1 + 1 + 1);

                first.SetResult();
                await Interface.UntilAsync(() => results.Grid.Source?.Count == 1);
                await Assert.That(results.Opacity).IsEqualTo(1);
                await Assert.That(window.Panes).IsEqualTo("Grid");
                await Assert.That(((MenuItem)results.Panel.Commands!(new(GridTargetKind.Header, -1, 0, default))[0]).IsEnabled).IsFalse();
                last.SetResult();
                await window.FinishedAsync();
                await Assert.That(window.Panes).IsEqualTo("Grid;Other");
            },
            new ResultPane("Other", static _ => true, static _ => new Border()));
    }

    /// <summary>The list of results leaves no scroll bar behind when the next script has a single result.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task HidesTheListOfResults() => EditorWindow.RunAsync(
        Answer,
        static async window =>
        {
            await window.ExecuteAsync(Read);
            var channel = window.Session.Channels[0];
            channel.Failure = new ArgumentException("It failed.");
            await window.ExecuteAsync(Read);
            await Assert.That(window.Results).IsEqualTo("Result 1 (3);Messages");
            channel.Failure = null;
            await window.ExecuteAsync(Read);
            await Assert.That(window.Panes).IsEqualTo("Grid;Other");
            await Assert.That(window.Results).IsEmpty();
            var strip = Interface.Find<ScrollViewer>(window.Editor.Results, static viewer => viewer.Content is TabStrip);
            foreach (var part in strip.GetVisualDescendants())
            {
                await Assert.That(part is ScrollBar { IsEffectivelyVisible: true, Orientation: Orientation.Horizontal }).IsFalse();
            }
        },
        new ResultPane("Other", static _ => true, static _ => new Border()));

    /// <summary>Creates the outcomes of a script.</summary>
    /// <param name="sql">Script.</param>
    /// <returns>Outcomes.</returns>
    private static IEnumerable<StatementResult> Answer(string sql) => [new(sql, SessionReader.Rows(Columns, Rows), 0)];

    /// <summary>Creates the names of the columns.</summary>
    /// <returns>The names.</returns>
    private static ColumnNames Named()
    {
        var names = new ColumnNames();
        names.Set(Columns.Split(','));
        return names;
    }

    /// <summary>Returns a row and ends when the test allows it.</summary>
    /// <param name="first">Allows the row.</param>
    /// <param name="last">Allows the end.</param>
    /// <returns>The row.</returns>
    private static async IAsyncEnumerable<object?[]> SlowAsync(Task first, Task last)
    {
        await first;
        yield return [1, "a"];
        await last;
    }

    /// <summary>Returns many rows.</summary>
    /// <returns>The rows.</returns>
    private static async IAsyncEnumerable<object?[]> ManyAsync()
    {
        await Task.CompletedTask;
        for (var row = 0; row < ManyRows; row++)
        {
            yield return [row, "a"];
        }
    }

    /// <summary>Uses a command of a column name.</summary>
    /// <param name="window">Editor.</param>
    /// <param name="command">Text of the command.</param>
    /// <param name="column">Column.</param>
    private static void Choose(EditorWindow window, string command, int column)
    {
        foreach (var item in window.Editor.Results.Panel.Commands!(new(GridTargetKind.Header, -1, column, default)))
        {
            if (item is MenuItem { IsEnabled: true } entry && entry.Header as string == command)
            {
                entry.RaiseEvent(new(MenuItem.ClickEvent));
            }
        }
    }

    /// <summary>Lists the second column in the order of the grid.</summary>
    /// <param name="window">Editor.</param>
    /// <returns>Names separated by commas.</returns>
    private static string Names(EditorWindow window)
    {
        var source = window.Editor.Results.Grid.Source!;
        var names = new List<string>();
        for (var row = 0; row < source.Count; row++)
        {
            names.Add((string)source.Row(row)![1]!);
        }

        return string.Join(',', names);
    }
}
