// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;
using ReactiveDB.PowerLoss;

namespace ReactiveDB.Paged.Tests;

/// <summary>Checks page caches that share a memory budget with statements and with each other.</summary>
public sealed class SharedBudgetTests
{
    /// <summary>Size of one page.</summary>
    private const long Page = PageCache.PageSize;

    /// <summary>Pages that fill the test budget.</summary>
    private const int Four = 4;

    /// <summary>Half of the test budget.</summary>
    private const int Two = 2;

    /// <summary>A statement takes pages back at once, and a waiting statement keeps the cache from growing.</summary>
    /// <param name="token">Test deadline.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task StatementTakesPagesBack(CancellationToken token)
    {
        var budget = new MemoryBudget(Four * Page, Four * Page);
        await using var cache = new PageCache(ReadPageAsync, long.MaxValue, budget);
        await FillAsync(cache, 0, Four, token);
        await Assert.That((cache.ResidentBytes, budget.UsedBytes)).IsEqualTo((Four * Page, Four * Page));
        var first = await budget.LeaseAsync(Two * Page, token);
        await Assert.That((cache.ResidentBytes, budget.UsedBytes)).IsEqualTo((Two * Page, Four * Page));

        // The most recently used pages stayed.
        await FillAsync(cache, Two, Two, token);
        await Assert.That(cache.Hits).IsEqualTo((long)Two);
        var second = budget.LeaseAsync(Four * Page, token).AsTask();
        await Assert.That((cache.ResidentBytes, budget.UsedBytes, second.IsCompleted)).IsEqualTo((0L, Two * Page, false));
        await FillAsync(cache, 0, Four, token);
        await Assert.That((cache.ResidentBytes, budget.UsedBytes)).IsEqualTo((0L, Two * Page));
        first.Leave(0);
        (await second).Leave(0);
        await FillAsync(cache, 0, Four, token);
        await Assert.That((cache.ResidentBytes, budget.UsedBytes)).IsEqualTo((Four * Page, Four * Page));
        await cache.DisposeAsync();
        await cache.DisposeAsync();
        await Assert.That((budget.UsedBytes, budget.PeakBytes)).IsEqualTo((0L, Four * Page));
        var last = await budget.LeaseAsync(Four * Page, token);
        last.Leave(0);
    }

    /// <summary>Disposal releases resident pages of a cache with and without a shared budget.</summary>
    /// <param name="shared">Whether the cache shares a budget.</param>
    /// <param name="token">Test deadline.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task DisposalReleasesResidentPages(bool shared, CancellationToken token)
    {
        var budget = new MemoryBudget(Four * Page, Page);
        var cache = new PageCache(ReadPageAsync, Two * Page, shared ? budget : null);
        await FillAsync(cache, 0, Four, token);
        await Assert.That((cache.ResidentBytes, budget.UsedBytes)).IsEqualTo((Two * Page, shared ? Two * Page : 0L));
        await cache.DisposeAsync();
        await Assert.That((cache.ResidentBytes, budget.UsedBytes)).IsEqualTo((0L, 0L));
    }

    /// <summary>A second cache receives an equal part of a full budget, and its own limit still applies.</summary>
    /// <param name="token">Test deadline.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task CachesShareFullBudget(CancellationToken token)
    {
        var budget = new MemoryBudget(Four * Page, Page);
        await using var first = new PageCache(ReadPageAsync, long.MaxValue, budget);
        await using var second = new PageCache(ReadPageAsync, long.MaxValue, budget);
        await using var small = new PageCache(ReadPageAsync, Page, budget);
        await FillAsync(first, 0, Four + 1, token);
        await Assert.That(first.ResidentBytes).IsEqualTo(Four * Page);
        await FillAsync(second, 0, Four, token);
        await Assert.That((first.ResidentBytes, second.ResidentBytes)).IsEqualTo((Two * Page, Two * Page));
        await FillAsync(small, 0, Four, token);
        await Assert.That(small.ResidentBytes).IsEqualTo(Page);
        await Assert.That((first.ResidentBytes + second.ResidentBytes + Page, budget.UsedBytes, budget.PeakBytes)).IsEqualTo((Four * Page, Four * Page, Four * Page));
    }

    /// <summary>A failed read takes no page from another cache.</summary>
    /// <param name="token">Test deadline.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task FailedReadKeepsPagesOfOtherCaches(CancellationToken token)
    {
        var budget = new MemoryBudget(Four * Page, Page);
        await using var full = new PageCache(ReadPageAsync, long.MaxValue, budget);
        await using var broken = new PageCache(static (_, _, _) => throw new IOException("Injected failure."), long.MaxValue, budget);
        await FillAsync(full, 0, Four, token);
        await Assert.That(async () => await broken.ReadAsync(0, token)).Throws<IOException>();
        await Assert.That((full.ResidentBytes, broken.ResidentBytes, budget.UsedBytes)).IsEqualTo((Four * Page, 0L, Four * Page));
    }

    /// <summary>Reads of different pages that finish while statements take and return memory deliver every page and count exactly.</summary>
    /// <param name="token">Test deadline.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task PendingReadsFinishDuringEviction(CancellationToken token)
    {
        var budget = new MemoryBudget(Two * Page, Two * Page);
        var file = new ControlledFile();
        await using var cache = new PageCache(file.Reader, long.MaxValue, budget);
        var reads = new Task<ReadOnlyMemory<byte>>[Four];
        var requests = new ControlledFile.Request[Four];
        for (var page = 0; page < Four; page++)
        {
            reads[page] = cache.ReadAsync(page, token).AsTask();
            requests[page] = await file.NextAsync(page);
        }

        await CompleteAsync(Four - 1, Page);
        var lease = await budget.LeaseAsync(Page, token);
        await CompleteAsync(1, Page);
        var waiting = budget.LeaseAsync(Two * Page, token).AsTask();
        await CompleteAsync(Two, 0);
        lease.Leave(0);
        (await waiting).Leave(0);
        await CompleteAsync(0, Page);
        await Assert.That((budget.UsedBytes, budget.PeakBytes)).IsEqualTo((Page, Two * Page));

        async Task CompleteAsync(int page, long resident)
        {
            requests[page].Complete();
            await Assert.That((await reads[page]).Span.ContainsAnyExcept((byte)page)).IsFalse();
            await Assert.That(cache.ResidentBytes).IsEqualTo(resident);
        }
    }

    /// <summary>Parallel readers of many pages in two caches and parallel leases never exceed the budget.</summary>
    /// <param name="token">Test deadline.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task ParallelReadersAndLeasesKeepBudget(CancellationToken token)
    {
        const int workers = 12;
        const int steps = 400;
        const int pages = 12;
        const int leasing = 3;
        var budget = new MemoryBudget(Four * Page, Two * Page);
        var caches = new[] { new PageCache(ReadPageAsync, long.MaxValue, budget), new PageCache(ReadPageAsync, long.MaxValue, budget) };
        var work = new Task<bool>[workers];
        for (var worker = 0; worker < workers; worker++)
        {
            var random = new SeededSequence(worker);
            var cache = caches[worker % caches.Length];
            var leases = worker % leasing == 0;
            work[worker] = Task.Run(
                async () =>
                {
                    var valid = true;
                    for (var step = 0; step < steps; step++)
                    {
                        if (leases)
                        {
                            var lease = await budget.LeaseAsync(random.Next(1, Two + 1) * Page, token);
                            await Task.Yield();
                            lease.Leave(0);
                            continue;
                        }

                        var number = random.Next(0, pages);
                        valid &= !(await cache.ReadAsync(number, token)).Span.ContainsAnyExcept((byte)number);
                    }

                    return valid;
                },
                token);
        }

        await Assert.That(await Task.WhenAll(work)).DoesNotContain(false);
        await Assert.That(budget.UsedBytes).IsEqualTo(caches[0].ResidentBytes + caches[1].ResidentBytes);
        await Assert.That(budget.PeakBytes).IsLessThanOrEqualTo(budget.TotalBytes);
        await caches[0].DisposeAsync();
        await caches[1].DisposeAsync();
        await Assert.That((budget.UsedBytes, budget.WaitingStatements)).IsEqualTo((0L, 0));
    }

    /// <summary>SQL over a column file, seeks and the page cache share a budget and return the results of separate limits.</summary>
    /// <param name="token">Test deadline.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Timeout(TestHangGuard.Milliseconds)]
    public async Task QueriesAndSeeksShareBudgetWithCache(CancellationToken token)
    {
        const int rows = 5_000;
        const int groups = 700;
        const int copies = 2;
        const int seek = 97;
        const long factor = 31;
        const long statement = 262_144;
        const long total = (Two * statement) + (Four * Page);
        string[] queries =
        [
            "SELECT id, value FROM app_readings() ORDER BY value DESC, id",
            "SELECT value, COUNT(*) AS n, SUM(id) AS total FROM app_readings() GROUP BY value ORDER BY value",
            "SELECT a.id, b.value FROM app_readings() a JOIN app_readings() b ON a.id = b.id ORDER BY a.id",
        ];
        using var file = new StoreFile();
        var budget = new MemoryBudget(total, statement);
        await Assert.That(async () => await PagedDatabase.OpenAsync(file.Path, Two, total, null!, token)).Throws<ArgumentNullException>();
        await using var paged = await PagedDatabase.OpenAsync(file.Path, Two, total, budget, token);
        _ = await paged.AppendAsync(AsyncEnumerable.Range(0, rows).Select(static row => new long[] { row, row * factor % groups }), token);
        var database = new Database([], [new ApplicationTableExtension(nameof(paged), "1.0.0", [paged.Current.AsTable("app_readings", "id", "value")])]);
        _ = await database.ExecuteSqlAsync("LOAD paged", token);
        var expected = new List<string>();
        foreach (var sql in queries)
        {
            expected.Add(await RenderAsync(database, sql, token));
        }

        await Assert.That(paged.ResidentBytes).IsGreaterThan(Four * Page);
        database.MemoryBudget = budget;
        var gate = await budget.LeaseAsync(total, token);
        await Assert.That(paged.ResidentBytes).IsEqualTo(0L);
        var work = new List<Task<string>>();
        for (var copy = 0; copy < copies; copy++)
        {
            foreach (var sql in queries)
            {
                work.Add(RenderAsync(database, sql, token));
            }
        }

        await Assert.That(budget.WaitingStatements).IsEqualTo(work.Count);
        gate.Leave(0);
        for (var key = 0; key < rows; key += seek)
        {
            await Assert.That((await paged.Current.FindAsync(key, token))![1]).IsEqualTo(key * factor % groups);
        }

        var actual = await Task.WhenAll(work);
        for (var index = 0; index < actual.Length; index++)
        {
            await Assert.That(actual[index]).IsEqualTo(expected[index % expected.Count]);
        }

        await Assert.That((budget.UsedBytes, budget.WaitingStatements)).IsEqualTo((paged.ResidentBytes, 0));
        await Assert.That(budget.PeakBytes).IsEqualTo(total);
        await paged.DisposeAsync();
        await Assert.That(budget.UsedBytes).IsEqualTo(0L);
    }

    /// <summary>Reads consecutive pages.</summary>
    /// <param name="cache">Tested cache.</param>
    /// <param name="first">First page.</param>
    /// <param name="count">Number of pages.</param>
    /// <param name="token">Test deadline.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task FillAsync(PageCache cache, int first, int count, CancellationToken token)
    {
        for (var page = first; page < first + count; page++)
        {
            await Assert.That((await cache.ReadAsync(page, token)).Span[0]).IsEqualTo((byte)page);
        }
    }

    /// <summary>Provides a generated page after a yield, so that reads interleave.</summary>
    /// <param name="buffer">Page buffer.</param>
    /// <param name="offset">File position.</param>
    /// <param name="token">Cancellation of the read.</param>
    /// <returns>Bytes read.</returns>
    private static async ValueTask<int> ReadPageAsync(Memory<byte> buffer, long offset, CancellationToken token)
    {
        await Task.Yield();
        token.ThrowIfCancellationRequested();
        buffer.Span.Fill((byte)(offset / PageCache.PageSize));
        return buffer.Length;
    }

    /// <summary>Renders a query result, one line for each row.</summary>
    /// <param name="database">Database.</param>
    /// <param name="sql">Query.</param>
    /// <param name="token">Test deadline.</param>
    /// <returns>Comparable text.</returns>
    private static async Task<string> RenderAsync(Database database, string sql, CancellationToken token)
    {
        var text = new StringBuilder();
        await foreach (var row in database.Current.QuerySql(sql, token))
        {
            foreach (var name in row.Keys.Order(StringComparer.Ordinal))
            {
                _ = text.Append(CultureInfo.InvariantCulture, $"{name}={row[name]};");
            }

            _ = text.Append('\n');
        }

        return text.ToString();
    }
}
