// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Concurrent;
using ReactiveDB.UI.Data.Results;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Tests.Data.Editing;

/// <summary>Tests paging without a source.</summary>
public sealed class TablePagesTests
{
    /// <summary>Rows of a large relation.</summary>
    private const int Large = 1_000_000;

    /// <summary>Rows of a small relation.</summary>
    private const int Small = 950;

    /// <summary>Rows of a page.</summary>
    private const int Page = PageSet.PageRows;

    /// <summary>Memory that a large relation can use.</summary>
    private const long MemoryLimit = 8_000_000;

    /// <summary>Relation without a known size.</summary>
    private static readonly TableModel Table = TestTable.Create("t", "id INTEGER!;name VARCHAR", "id");

    /// <summary>Every row of a large relation can be shown while only a few pages stay in memory.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    [NotInParallel]
    public async Task LargeRelationKeepsFewPages()
    {
        const int Step = 970;
        await using var pages = new TablePages(static () => new GeneratedReader(Large), TestTable.Query(Table));
        await Eventually.HoldsAsync(() => pages.Status.Value is { IsExact: true, IsLoading: false });
        await Assert.That(pages.Count).IsEqualTo(Large);
        var before = GC.GetTotalMemory(true);
        var wrong = 0;
        for (var index = 0; index < Large; index += Step)
        {
            var row = pages.Row(index);
            if (row is null)
            {
                await Eventually.HoldsAsync(() => pages.Row(index) is not null);
                row = pages.Row(index);
            }

            wrong += Equals(row![0], index) ? 0 : 1;
        }

        await Assert.That(wrong).IsEqualTo(0);
        await Assert.That(pages.Pages).IsLessThanOrEqualTo(PageSet.MaximumPages);
        await Assert.That(GC.GetTotalMemory(true) - before).IsLessThan(MemoryLimit);
    }

    /// <summary>The count starts with the catalog value and becomes exact, and a page after the end corrects it.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task CountStartsWithEstimate()
    {
        const int Estimate = 1300;
        const int AfterEnd = 1200;
        var counting = new Gate();
        await using var pages = new TablePages(() => new GeneratedReader(Small) { WaitCount = counting.Opened }, TestTable.Query(Table with { Rows = Estimate }));
        await Eventually.HoldsAsync(() => pages.Row(0) is not null);
        await Assert.That(pages.Count).IsEqualTo(Estimate);
        await Assert.That(pages.Status.Value.IsExact).IsFalse();
        _ = pages.Row(AfterEnd);
        await Eventually.HoldsAsync(() => pages.Count == AfterEnd);
        counting.Open();
        await Eventually.HoldsAsync(() => pages.Status.Value.IsExact);
        await Assert.That(pages.Count).IsEqualTo(Small);
    }

    /// <summary>The exact number of rows of a description applies only once. After a refresh, rows that were added or deleted in the meantime are counted.</summary>
    /// <param name="present">Rows after the change.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments(Page + Page + 1)]
    [Arguments(Page + Page - 1)]
    [Arguments(Small)]
    public async Task RefreshCountsAgain(int present)
    {
        const int before = Page + Page;
        var rows = before;
        await using var pages = new TablePages(() => new GeneratedReader(rows), TestTable.Query(Table with { Rows = before, IsExactCount = true }));
        await Eventually.HoldsAsync(() => pages.Row(0) is not null);
        await Assert.That(pages.Status.Value.IsExact).IsTrue();
        rows = present;
        pages.Refresh();
        await Eventually.HoldsAsync(() => pages.Count == present);
        await Eventually.HoldsAsync(() => pages.Row(present - 1) is not null);
        await Assert.That(pages.Status.Value.IsExact).IsTrue();
    }

    /// <summary>A relation of unknown size grows while the user scrolls.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task UnknownCountGrows()
    {
        await using var pages = new TablePages(static () => new GeneratedReader(Small) { WaitCount = new Gate().Opened }, TestTable.Query(Table));
        for (var next = 0; next < Small; next += Page)
        {
            var row = next;
            await Eventually.HoldsAsync(() => pages.Count > row || row == 0);
            await Eventually.HoldsAsync(() => pages.Row(row) is not null);
        }

        // The status follows the rows.
        await Eventually.HoldsAsync(() => pages.Status.Value == new PageStatus(Small, true, false, null));
        await Assert.That(pages.Row(Small - 1)![0]).IsEqualTo(Small - 1);
    }

    /// <summary>The latest position is loaded first, and reads of pages that were passed are stopped.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task StaleRequestsStop()
    {
        const int First = 10;
        const int Last = 60;

        // The first and last page, their neighbors, and what a busy machine had started before it learned about the next page. 51 pages were asked for.
        const int Few = 10;
        var gate = new Gate();
        var reader = new GeneratedReader(Large) { Wait = offset => offset == 0 ? Task.CompletedTask : gate.Opened };
        await using var pages = new TablePages(() => reader, TestTable.Query(Table));
        await Eventually.HoldsAsync(() => pages.Status.Value.IsExact);
        _ = pages.Row(First * Page);
        await Eventually.HoldsAsync(() => reader.Waiting == 1);
        for (var page = First; page <= Last; page++)
        {
            _ = pages.Row(page * Page);
        }

        await Eventually.HoldsAsync(() => reader.Stopped.Contains((long)First * Page));
        gate.Open();
        await Eventually.HoldsAsync(() => pages.Row(Last * Page) is not null && !pages.Status.Value.IsLoading);
        await Assert.That(reader.Finished.Length).IsLessThanOrEqualTo(Few);
    }

    /// <summary>The page after the visible one loads in advance, in the direction of the movement.</summary>
    /// <param name="page">Page shown after the first one.</param>
    /// <param name="next">Page shown after that.</param>
    /// <param name="ahead">Page that loads in advance.</param>
    /// <returns>Completion of the test.</returns>
    [Test]
    [Arguments(1, 1, 2)]
    [Arguments(5, 6, 7)]
    [Arguments(20, 15, 14)]
    public async Task NeighborLoadsAhead(int page, int next, int ahead)
    {
        var reader = new GeneratedReader(Large);
        await using var pages = new TablePages(() => reader, TestTable.Query(Table));
        await Eventually.HoldsAsync(() => pages.Status.Value.IsExact);
        await Eventually.HoldsAsync(() => pages.Row(page * Page) is not null);
        await Eventually.HoldsAsync(() => pages.Row(next * Page) is not null);
        await Eventually.HoldsAsync(() => reader.Finished.Contains((long)ahead * Page));
    }

    /// <summary>A failure is reported once and loading continues after a retry.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task FailureWaitsForRetry()
    {
        var reader = new GeneratedReader(Small) { Failure = new IOException("The network is down.") };
        await using var pages = new TablePages(() => reader, TestTable.Query(Table));
        await Eventually.HoldsAsync(() => pages.Status.Value.Error is not null);
        await Assert.That(pages.Status.Value.IsLoading).IsFalse();
        await Assert.That(pages.Status.Value.Error!.Message).IsEqualTo("The network is down.");
        await Assert.That(pages.Row(0)).IsNull();
        await Assert.That(reader.Finished).IsEmpty();
        pages.Retry();
        await Eventually.HoldsAsync(() => pages.Row(0) is not null);
        await Assert.That(pages.Status.Value.Error).IsNull();
    }

    /// <summary>A new order keeps the old rows until its first page arrives, then replaces them.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task NewQueryReplacesRows()
    {
        var gate = new Gate();
        var readers = new List<GeneratedReader>();
        await using var pages = new TablePages(Open, TestTable.Query(Table));
        await Eventually.HoldsAsync(() => pages.Row(0) is not null);
        var changes = new List<int>();
        using var subscription = pages.Changed!.Subscribe(new CallbackObserver<int>(changes.Add));
        pages.Show(TestTable.Query(Table, "-id"));
        await Assert.That(pages.Status.Value.IsLoading).IsTrue();
        await Assert.That(pages.Row(0)![0]).IsEqualTo(0);
        gate.Open();
        await Eventually.HoldsAsync(() => pages.Row(0) is [Small - 1, ..]);
        await Eventually.HoldsAsync(() => readers[0].IsClosed);
        await Assert.That(changes).Contains(-1);
        await Assert.That(pages.Query.Sort[0].Descending).IsTrue();

        GeneratedReader Open()
        {
            var isFirst = readers.Count == 0;
            readers.Add(new(Small) { Wait = _ => isFirst ? Task.CompletedTask : gate.Opened });
            return readers[^1];
        }
    }

    /// <summary>A refresh keeps the position, and a failed refresh keeps the rows.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task RefreshKeepsPosition()
    {
        const int Position = 700;
        var total = Small;
        Exception? failure = null;
        await using var pages = new TablePages(() => new GeneratedReader(total) { Failure = failure }, TestTable.Query(Table));
        await Eventually.HoldsAsync(() => pages.Row(Position) is not null && pages.Count == Small);
        (total, failure) = (Large, new IOException("gone"));
        pages.Refresh();
        await Eventually.HoldsAsync(() => pages.Status.Value.Error is IOException);
        await Assert.That(pages.Row(Position)![0]).IsEqualTo(Position);
        await Assert.That(pages.Count).IsEqualTo(Small);
        failure = null;
        pages.Retry();
        await Eventually.HoldsAsync(() => pages.Count == Large);
        await Assert.That(pages.Row(Position)![0]).IsEqualTo(Position);
        await Assert.That(pages.Status.Value.Error).IsNull();
    }

    /// <summary>A refresh reads only the visible page. The number of rows stays until they are counted again, so that nothing below the page moves.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task RefreshReadsOnlyTheVisiblePage()
    {
        var counting = new Gate();
        var readers = new List<GeneratedReader>();
        await using var pages = new TablePages(Open, TestTable.Query(Table));
        await Eventually.HoldsAsync(() => pages.Row(0) is not null && pages.Count == Large);
        var version = pages.Version;
        pages.Refresh();
        await Assert.That(pages.IsReplacing).IsFalse();
        await Eventually.HoldsAsync(() => pages.Version != version);
        await Assert.That(pages.Count).IsEqualTo(Large);
        await Assert.That(pages.HasMore).IsTrue();
        await Assert.That(pages.Find(static row => row[0] is 1)).IsEqualTo(1);
        await Assert.That(readers[1].Finished).IsEquivalentTo([0L]);
        await Assert.That(pages.IsComplete).IsFalse();
        counting.Open();
        await Eventually.HoldsAsync(() => pages.Count == Small && !pages.HasMore);

        GeneratedReader Open()
        {
            readers.Add(readers.Count == 0 ? new(Large) : new(Small) { WaitCount = counting.Opened });
            return readers[^1];
        }
    }

    /// <summary>Rows, their number and their replacement only change where the owner lets them, so that a row keeps its place while something is done with it.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task RowsChangeWhereTheyAreUsed()
    {
        const int known = Page + 1;
        var changes = new ConcurrentQueue<(Action Change, TaskCompletionSource Completion)>();
        await using var pages = new TablePages(static () => new GeneratedReader(Small), TestTable.Query(Table), Apply);
        await Eventually.HoldsAsync(() => changes.Count == 1);
        await Assert.That($"{pages.Count} {pages.Loaded(0) is null}").IsEqualTo("0 True");
        Run();
        await Assert.That($"{pages.Count} {pages.Loaded(0) is null}").IsEqualTo($"{known} False");
        await Eventually.HoldsAsync(() => changes.Count == 1);
        await Assert.That(pages.Count).IsEqualTo(known);
        Run();
        await Assert.That($"{pages.Count} {pages.HasMore}").IsEqualTo($"{Small} False");

        var version = pages.Version;
        pages.Refresh();
        await Eventually.HoldsAsync(() => changes.Count == 1);
        Run();
        await Eventually.HoldsAsync(() => !changes.IsEmpty);
        await Assert.That(pages.Version).IsEqualTo(version);
        while (pages.Version == version)
        {
            await Eventually.HoldsAsync(() => !changes.IsEmpty);
            Run();
        }

        await Assert.That(pages.Loaded(0)).IsNotNull();

        Task Apply(Action change)
        {
            var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            changes.Enqueue((change, completion));
            return completion.Task;
        }

        void Run()
        {
            if (!changes.TryDequeue(out var next))
            {
                return;
            }

            next.Change();
            next.Completion.SetResult();
        }
    }

    /// <summary>The rows of another query are announced until they are shown.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task OtherRowsAreOnTheirWay()
    {
        var gate = new Gate();
        var isFirst = true;
        await using var pages = new TablePages(Open, TestTable.Query(Table));
        await Eventually.HoldsAsync(() => pages.IsComplete);
        pages.Show(TestTable.Query(Table, "-id"));
        await Assert.That(pages.IsReplacing).IsTrue();
        gate.Open();
        await Eventually.HoldsAsync(() => !pages.IsReplacing);
        await Assert.That(pages.Find(static row => row[0] is 0)).IsEqualTo(Page - 1);

        GeneratedReader Open()
        {
            var wait = isFirst ? Task.CompletedTask : gate.Opened;
            isFirst = false;
            return new(Page) { Wait = _ => wait };
        }
    }

    /// <summary>The end of a relation that is still being counted stays while it is held, also after a refresh, and grows again afterwards.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task HeldEndWaitsForTheCount()
    {
        const int known = Page + 1;
        var counting = new Gate();
        await using var pages = new TablePages(() => new GeneratedReader(Small) { WaitCount = counting.Opened }, TestTable.Query(Table));
        await Eventually.HoldsAsync(() => pages.Count == known);
        pages.Hold(true);
        await Eventually.HoldsAsync(() => pages.Row(Page) is not null);
        await Assert.That(pages.Count).IsEqualTo(known);
        pages.Hold(false);
        await Assert.That(pages.Count).IsEqualTo(known + Page);
        pages.Hold(true);
        counting.Open();
        await Eventually.HoldsAsync(() => pages.Count == Small);
    }

    /// <summary>A long range is read to its end although other pages are shown meanwhile, and its reader closes afterwards.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task RangesSurviveRefresh()
    {
        var gate = new Gate();
        var readers = new List<GeneratedReader>();
        await using var pages = new TablePages(
            () =>
            {
                readers.Add(new(Small));
                return readers[^1];
            },
            TestTable.Query(Table));
        await Eventually.HoldsAsync(() => pages.Status.Value is { IsExact: true, IsLoading: false });
        readers[0].Wait = offset => offset < Page + Page ? Task.CompletedTask : gate.Opened;
        var reading = pages.ReadAsync(Page, Small - Page, CancellationToken.None).ToListAsync().AsTask();
        await Eventually.HoldsAsync(() => readers[0].Waiting != 0);
        pages.Refresh();
        await Eventually.HoldsAsync(() => readers.Count > 1 && readers[1].Finished.Length != 0 && pages.Status.Value is { IsExact: true, IsLoading: false });
        gate.Open();
        var rows = await reading;
        await Assert.That(rows.Count).IsEqualTo(Small - Page);
        await Assert.That(rows[^1][0]).IsEqualTo(Small - 1);
        await Eventually.HoldsAsync(() => readers[0].IsClosed);
        await Assert.That(readers[1].IsClosed).IsFalse();
    }

    /// <summary>Single rows and long ranges are read without disturbing the visible pages.</summary>
    /// <returns>Completion of the test.</returns>
    [Test]
    public async Task RangesDoNotReplacePages()
    {
        const int Start = 150;
        const int Length = 100_000;
        await using var pages = new TablePages(static () => new GeneratedReader(Large), TestTable.Query(Table));
        await Eventually.HoldsAsync(() => pages.Status.Value.IsExact);
        await Assert.That((await pages.RowAsync(Large - 1, CancellationToken.None))![0]).IsEqualTo(Large - 1);
        await Assert.That(await pages.RowAsync(Large, CancellationToken.None)).IsNull();
        var expected = Start;
        var wrong = 0;
        await foreach (var row in pages.ReadAsync(Start, Length, CancellationToken.None))
        {
            wrong += Equals(row[0], expected) ? 0 : 1;
            expected++;
        }

        await Assert.That(wrong).IsEqualTo(0);
        await Assert.That(expected).IsEqualTo(Start + Length);
        await Assert.That(pages.Pages).IsEqualTo(1);
    }
}
