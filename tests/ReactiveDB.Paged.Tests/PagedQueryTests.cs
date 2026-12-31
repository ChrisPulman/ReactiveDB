// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Channels;
using ReactiveDB.Paged;
using ReactiveDB.PowerLoss;

namespace ReactiveDB.Paged.Tests;

/// <summary>Compares SQL over a column file with a scan that ignores all hints, and counts the pages that each query reads.</summary>
public sealed class PagedQueryTests
{
    /// <summary>Table function that uses the hints.</summary>
    private const string Hinted = "app_paged";

    /// <summary>Table function that returns every row.</summary>
    private const string Plain = "app_plain";

    /// <summary>Name of the second column.</summary>
    private const string Value = "value";

    /// <summary>Name of the last column.</summary>
    private const string Other = "other";

    /// <summary>Test schema width.</summary>
    private const int Columns = 3;

    /// <summary>Cache that holds the complete file, so that each page is counted once.</summary>
    private const long CacheBytes = 4_194_304;

    /// <summary>Rows of the page counting file.</summary>
    private const int RowCount = 20_000;

    /// <summary>Rows of the budget tests, just enough that each query needs temporary storage.</summary>
    private const int BudgetRowCount = 2_000;

    /// <summary>Distinct values of the second column.</summary>
    private const int Groups = 700;

    /// <summary>Finite budget below the size of the input.</summary>
    private const long Budget = 262_144;

    /// <summary>Temporary storage allowance.</summary>
    private const long SpillBudget = 64_000_000;

    /// <summary>Rows in a page of three columns.</summary>
    private const int PageRows = 678;

    /// <summary>Queries of the budget tests, each with a total order.</summary>
    private static readonly string[] Spilling =
    [
        "SELECT id, value, other FROM app_paged() ORDER BY value DESC, id",
        "SELECT value, COUNT(*) AS n, SUM(other) AS total FROM app_paged() GROUP BY value ORDER BY value",
        "SELECT DISTINCT value, other FROM app_paged() ORDER BY other DESC, value",
    ];

    /// <summary>Random queries return the same rows in the same order with and without hints.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task HintsNeverChangeResults()
    {
        const int seed = 801;
        const int queries = 250;
        const int commits = 6;
        const int commitRows = 900;
        const int widestGap = 4;
        var random = new SeededSequence(seed);
        using var file = new StoreFile();
        await using var paged = await PagedDatabase.OpenAsync(file.Path, Columns, CacheBytes, CancellationToken.None);
        var key = -commitRows;
        for (var commit = 0; commit < commits; commit++)
        {
            var rows = new long[random.Next(1, commitRows)][];
            for (var index = 0; index < rows.Length; index++)
            {
                key += random.Next(1, widestGap);
                rows[index] = [key, random.Next(-Columns, Columns), key % Groups];
            }

            _ = await paged.AppendAsync(Stream(rows), CancellationToken.None);
        }

        var database = await CreateAsync(paged.Current);
        for (var index = 0; index < queries; index++)
        {
            var sql = RandomQuery(random, key);
            var expected = await RenderAsync(database, sql.Replace("@", Plain, StringComparison.Ordinal));
            await Assert.That((sql, await RenderAsync(database, sql.Replace("@", Hinted, StringComparison.Ordinal)))).IsEqualTo((sql, expected));
        }
    }

    /// <summary>A binary search of 30 pages reads at most five pages and reuses its entire path.</summary>
    /// <param name="key">Key to find.</param>
    /// <param name="pages">Exact number of distinct pages visited.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0, 5)]
    [Arguments(15 * PageRows, 1)]
    [Arguments(12_345, 5)]
    [Arguments(RowCount - 1, 4)]
    [Arguments(RowCount, 4)]
    public async Task ColdAndWarmLookupReadExactPages(int key, int pages)
    {
        using var file = new StoreFile();
        await FillAsync(file, RowCount);
        await using var paged = await PagedDatabase.OpenAsync(file.Path, Columns, CacheBytes, CancellationToken.None);
        var cold = await paged.Current.FindAsync(key, CancellationToken.None);
        await Assert.That(cold?[0]).IsEqualTo(key == RowCount ? null : (long?)key);
        await Assert.That((paged.Misses, paged.Hits)).IsEqualTo(((long)pages, 0L));
        var warm = await paged.Current.FindAsync(key, CancellationToken.None);
        await Assert.That(warm?[0]).IsEqualTo(cold?[0]);
        await Assert.That((paged.Misses, paged.Hits)).IsEqualTo(((long)pages, (long)pages));
    }

    /// <summary>A lookup, a range and a limited query read only the pages that they need.</summary>
    /// <param name="condition">Query after the table.</param>
    /// <param name="rows">Expected rows.</param>
    /// <param name="pages">Distinct pages read by the seek and scan.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("WHERE id = 12345", 1, 5)]
    [Arguments("WHERE id = 12345 AND value = -1", 0, 5)]
    [Arguments("WHERE id = 99999", 0, 4)]
    [Arguments("WHERE id >= 5000 AND id < 7000", 2000, 8)]
    [Arguments("WHERE id < 100", 100, 1)]
    [Arguments("WHERE id <= 677", PageRows, 1)]
    [Arguments("WHERE id > 19990", 9, 5)]
    [Arguments("WHERE id > 7 AND id < 7", 0, 0)]
    [Arguments("WHERE id < -9223372036854775808", 0, 0)]
    [Arguments("WHERE id > 9223372036854775807", 0, 0)]
    [Arguments("LIMIT 5", 5, 1)]
    [Arguments("LIMIT 678", PageRows, 1)]
    [Arguments("LIMIT 679", PageRows + 1, 2)]
    [Arguments("LIMIT 0", 0, 0)]
    [Arguments("WHERE id >= 5000 LIMIT 5", 5, 5)]
    public async Task QueriesReadOnlyNeededPages(string condition, int rows, int pages)
    {
        using var file = new StoreFile();
        await FillAsync(file, RowCount);
        await using var paged = await PagedDatabase.OpenAsync(file.Path, Columns, CacheBytes, CancellationToken.None);
        var database = await CreateAsync(paged.Current);
        var expected = await RenderAsync(database, $"SELECT id, other FROM {Plain}() {condition}");
        await Assert.That(paged.Misses).IsLessThanOrEqualTo((RowCount / PageRows) + 1L);
        await using var fresh = await ReopenAsync(paged, file);
        database = await CreateAsync(fresh.Current);
        await Assert.That(await RenderAsync(database, $"SELECT id, other FROM {Hinted}() {condition}")).IsEqualTo(expected);
        await Assert.That(expected.AsSpan().Count('\n')).IsEqualTo(rows);
        await Assert.That(fresh.Misses).IsEqualTo((long)pages);
    }

    /// <summary>Only requested columns are copied from a page, and the limit counts rows after the key range.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ScansCopyOnlyRequestedColumns()
    {
        const long first = 700;
        const int limit = 3;
        using var file = new StoreFile();
        await FillAsync(file, RowCount);
        await using var paged = await PagedDatabase.OpenAsync(file.Path, Columns, CacheBytes, CancellationToken.None);
        var scan = new ApplicationTableScan([], [0, Columns - 1], [new(0, ">=", first)], limit);
        var rows = new List<object?[]>();
        await foreach (var batch in paged.Current.AsTable(Hinted, "id", Value, Other).Reader(scan, CancellationToken.None))
        {
            rows.AddRange(batch);
        }

        await Assert.That(rows.Count).IsEqualTo(limit);
        for (var index = 0; index < limit; index++)
        {
            await Assert.That(rows[index]).IsEquivalentTo((object?[])[first + index, null, -(first + index) % Columns]);
        }
    }

    /// <summary>A bound generation stays fixed after an append. SQL over the next watched generation finds the new rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WatchedGenerationMakesAppendedRowsVisible()
    {
        using var file = new StoreFile();
        using var deadline = new CancellationTokenSource(TestHangGuard.Duration);
        await using var paged = await PagedDatabase.OpenAsync(file.Path, Columns, CacheBytes, deadline.Token);
        await using var watch = paged.WatchAsync(deadline.Token).GetAsyncEnumerator(deadline.Token);
        _ = await watch.MoveNextAsync();
        var before = await CreateAsync(watch.Current);
        _ = await paged.AppendAsync(OneRowAsync(), deadline.Token);
        _ = await watch.MoveNextAsync();
        var after = await CreateAsync(watch.Current);

        await Assert.That(await CountAsync(before)).IsEqualTo(0L);
        await Assert.That(await CountAsync(after)).IsEqualTo(1L);

        static async Task<object?> CountAsync(Database database) =>
            (await database.Current.QuerySql($"SELECT count(*) AS total FROM {Hinted}()", CancellationToken.None).SingleAsync())["total"];

        static async IAsyncEnumerable<long[]> OneRowAsync()
        {
            await Task.Yield();
            yield return new long[Columns];
        }
    }

    /// <summary>A page is verified when it is loaded, and not again when it is resident.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ResidentPagesAreNotVerifiedAgain()
    {
        const int key = 3;
        using var file = new StoreFile();
        await FillAsync(file, RowCount);
        await using var stream = new FileStream(file.Path, FileMode.Open, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.Asynchronous);
        var manifest = await ManifestRecovery.OpenAsync(stream, Columns, CancellationToken.None);
        await using var cache = new PageCache(stream, CacheBytes);
        var snapshot = new PagedSnapshot(cache, manifest with { End = PageManifest.First + 1 });
        await Assert.That((await snapshot.FindAsync(key, CancellationToken.None))![0]).IsEqualTo((long)key);
        var resident = await cache.ReadAsync(PageManifest.First, CancellationToken.None);
        MemoryMarshal.AsMemory(resident).Span[^1] ^= 1;
        await Assert.That((await snapshot.FindAsync(key, CancellationToken.None))![0]).IsEqualTo((long)key);
        await Assert.That(cache.Misses).IsEqualTo(1L);
    }

    /// <summary>A damaged page is rejected on each access and never becomes resident.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DamagedPagesNeverBecomeResident()
    {
        using var file = new StoreFile();
        await file.CommitAsync(1);
        await file.FlipAsync((PageManifest.First * PageCache.PageSize) + ColumnPage.HeaderSize);
        await using var paged = await file.OpenAsync();
        for (var attempt = 1; attempt <= Columns; attempt++)
        {
            await Assert.That(async () => await paged.Current.FindAsync(0, CancellationToken.None)).Throws<InvalidDataException>();
            await Assert.That(paged.ResidentBytes).IsEqualTo(0L);
            await Assert.That(paged.Misses).IsEqualTo((long)attempt);
        }
    }

    /// <summary>A finite memory budget limits the reservations of SQL over a column file and does not change its results.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FiniteBudgetKeepsResults()
    {
        using var file = new StoreFile();
        await FillAsync(file, BudgetRowCount);
        await using var paged = await PagedDatabase.OpenAsync(file.Path, Columns, CacheBytes, CancellationToken.None);
        var database = await CreateAsync(paged.Current);
        foreach (var sql in Spilling)
        {
            var expected = await RenderAsync(database, sql);
            _ = await database.ExecuteSqlAsync($"SET query_memory_bytes = {Budget}", CancellationToken.None);
            using var account = new SqlQueryResources(Budget, SpillBudget);
            using (new SqlStatementLimits.AccountScope(account))
            {
                await Assert.That((sql, await RenderAsync(database, sql))).IsEqualTo((sql, expected));
            }

            await AssertReleasedAsync(account);
            _ = await database.ExecuteSqlAsync("RESET query_memory_bytes", CancellationToken.None);
        }
    }

    /// <summary>Several subscriptions with spilling queries run at the same time, each within its own budget, and release everything.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [NotInParallel]
    public async Task ConcurrentSubscriptionsKeepBudgets()
    {
        using var deadline = new CancellationTokenSource(TestHangGuard.Duration);
        using var file = new StoreFile();
        await FillAsync(file, BudgetRowCount);
        await using var paged = await PagedDatabase.OpenAsync(file.Path, Columns, CacheBytes, deadline.Token);
        var database = await CreateAsync(paged.Current);
        var expected = new string[Spilling.Length];
        for (var index = 0; index < expected.Length; index++)
        {
            expected[index] = await RenderAsync(database, Spilling[index]);
        }

        _ = await database.ExecuteSqlAsync($"SET query_memory_bytes = {Budget}", deadline.Token);
        var accounts = new List<SqlQueryResources>();
        var sinks = new List<Sink>();
        var subscriptions = new List<IDisposable>();
        try
        {
            for (var index = 0; index < Spilling.Length; index++)
            {
                var account = new SqlQueryResources(Budget, SpillBudget);
                accounts.Add(account);
                var sink = new Sink();
                sinks.Add(sink);
                using var scope = new SqlStatementLimits.AccountScope(account);
                subscriptions.Add(database.ObserveQuery(Spilling[index], deadline.Token).Subscribe(sink));
            }

            await AssertResultsAsync(sinks, expected, 0, deadline.Token);
            _ = await database.ExecuteSqlAsync("CREATE TABLE changed (id INTEGER)", deadline.Token);
            await AssertResultsAsync(sinks, expected, 1, deadline.Token);
            foreach (var account in accounts)
            {
                await AssertReleasedAsync(account);
            }
        }
        finally
        {
            subscriptions.ForEach(static subscription => subscription.Dispose());
            accounts.ForEach(static account => account.Dispose());
        }
    }

    /// <summary>Requires the next result of every subscription.</summary>
    /// <param name="sinks">Subscriptions.</param>
    /// <param name="expected">Results without a budget.</param>
    /// <param name="round">Commits before this result.</param>
    /// <param name="token">Test deadline.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task AssertResultsAsync(List<Sink> sinks, string[] expected, int round, CancellationToken token)
    {
        for (var index = 0; index < sinks.Count; index++)
        {
            var observation = await sinks[index].Values.Reader.ReadAsync(token);
            var text = new StringBuilder();
            foreach (var row in observation.Rows)
            {
                Append(text, row);
            }

            await Assert.That((round, index, text.ToString())).IsEqualTo((round, index, expected[index]));
        }
    }

    /// <summary>Checks that a query used temporary storage, stayed within its budget and returned everything.</summary>
    /// <param name="account">Observed account.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task AssertReleasedAsync(SqlQueryResources account)
    {
        await Assert.That(account.SpillBytesWritten).IsGreaterThan(0L);
        await Assert.That(account.PeakMemoryReservedBytes).IsGreaterThan(0L);
        await Assert.That(account.PeakMemoryReservedBytes).IsLessThanOrEqualTo(Budget);
        await Assert.That(account.MemoryReservedBytes).IsEqualTo(0L);
        await Assert.That(account.SpillReservedBytes).IsEqualTo(0L);
        await Assert.That(account.OwnedSpillFileCount).IsEqualTo(0);
        await Assert.That(account.CleanupFailures).IsEmpty();
    }

    /// <summary>Creates a query with random columns, comparisons and limit.</summary>
    /// <param name="random">Seeded source.</param>
    /// <param name="last">Largest key.</param>
    /// <returns>SQL with a placeholder for the table function.</returns>
    private static string RandomQuery(SeededSequence random, int last)
    {
        const int most = 4;
        const int orders = 5;
        const int limits = 1500;
        string[] selections = ["*", "id", Other, "value, id", "other AS renamed, value", "COUNT(*) AS n", "id + value AS computed"];
        string[] operators = ["=", "<", "<=", ">", ">=", "<>", "!="];
        var sql = new StringBuilder($"SELECT {selections[random.Next(0, selections.Length)]} FROM @()");
        var comparisons = random.Next(0, most);
        for (var index = 0; index < comparisons; index++)
        {
            var (column, value) = random.Next(0, most) switch
            {
                0 => (Value, random.Next(-Columns, Columns)),
                1 => (Other, random.Next(0, Groups)),
                _ => ("id", random.Next(-last, last + most)),
            };
            _ = sql.Append(CultureInfo.InvariantCulture, $" {(index == 0 ? "WHERE" : "AND")} {column} {operators[random.Next(0, operators.Length)]} {value}");
        }

        if (random.Next(0, orders) == 0 && !sql.ToString().Contains("COUNT", StringComparison.Ordinal))
        {
            _ = sql.Append(" ORDER BY id DESC");
        }

        return random.Next(0, 1 + 1) == 0 ? sql.ToString() : sql.Append(CultureInfo.InvariantCulture, $" LIMIT {random.Next(0, limits)}").ToString();
    }

    /// <summary>Writes consecutive keys.</summary>
    /// <param name="file">New store.</param>
    /// <param name="count">Number of rows.</param>
    /// <returns>Write completion.</returns>
    private static async Task FillAsync(StoreFile file, int count)
    {
        var rows = new long[count][];
        for (var index = 0; index < rows.Length; index++)
        {
            rows[index] = [index, index % Groups, -index % Columns];
        }

        await using var database = await PagedDatabase.OpenAsync(file.Path, Columns, CacheBytes, CancellationToken.None);
        _ = await database.AppendAsync(Stream(rows), CancellationToken.None);
    }

    /// <summary>Opens the file again with empty counters.</summary>
    /// <param name="paged">Open file, which this method closes.</param>
    /// <param name="file">Store.</param>
    /// <returns>Open file.</returns>
    private static async Task<PagedDatabase> ReopenAsync(PagedDatabase paged, StoreFile file)
    {
        await paged.DisposeAsync();
        return await PagedDatabase.OpenAsync(file.Path, Columns, CacheBytes, CancellationToken.None);
    }

    /// <summary>Registers a snapshot with and without hints.</summary>
    /// <param name="snapshot">Column file generation.</param>
    /// <returns>Database with both table functions.</returns>
    private static async Task<Database> CreateAsync(PagedSnapshot snapshot)
    {
        var hinted = snapshot.AsTable(Hinted, "id", Value, Other);
        var plain = new ApplicationTableFunction(Plain, [], hinted.Columns, (_, token) => ScanAsync(snapshot, token)) { EnablePushdown = false };
        var database = new Database([], [new ApplicationTableExtension("paged", "1.0.0", [hinted, plain])]);
        _ = await database.ExecuteSqlAsync("LOAD paged", CancellationToken.None);
        return database;
    }

    /// <summary>Returns every row and column.</summary>
    /// <param name="snapshot">Column file generation.</param>
    /// <param name="token">Read cancellation.</param>
    /// <returns>Batches of one row.</returns>
    private static async IAsyncEnumerable<IReadOnlyList<object?[]>> ScanAsync(PagedSnapshot snapshot, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken token)
    {
        await foreach (var row in snapshot.ScanAsync(token))
        {
            yield return [Array.ConvertAll(row, static value => (object?)value)];
        }
    }

    /// <summary>Renders the result of a query, one line for each row.</summary>
    /// <param name="database">Database.</param>
    /// <param name="sql">Query.</param>
    /// <returns>Comparable text.</returns>
    private static async Task<string> RenderAsync(Database database, string sql)
    {
        var text = new StringBuilder();
        await foreach (var row in database.Current.QuerySql(sql, CancellationToken.None))
        {
            Append(text, row);
        }

        return text.ToString();
    }

    /// <summary>Renders one row independent of the column order in its map.</summary>
    /// <param name="text">Destination.</param>
    /// <param name="row">Result row.</param>
    private static void Append(StringBuilder text, IReadOnlyDictionary<string, object?> row)
    {
        foreach (var name in row.Keys.Order(StringComparer.Ordinal))
        {
            _ = text.Append(CultureInfo.InvariantCulture, $"{name}={row[name]};");
        }

        _ = text.Append('\n');
    }

    /// <summary>Streams rows.</summary>
    /// <param name="rows">Rows in key order.</param>
    /// <returns>The rows.</returns>
    private static async IAsyncEnumerable<long[]> Stream(long[][] rows)
    {
        await Task.CompletedTask;
        foreach (var row in rows)
        {
            yield return row;
        }
    }

    /// <summary>Collects the results of one subscription.</summary>
    private sealed class Sink : IObserver<QueryObservation>
    {
        /// <summary>Gets the results in order.</summary>
        internal Channel<QueryObservation> Values { get; } = Channel.CreateUnbounded<QueryObservation>();

        /// <inheritdoc/>
        public void OnCompleted() => _ = Values.Writer.TryComplete();

        /// <inheritdoc/>
        public void OnError(Exception error) => _ = Values.Writer.TryComplete(error);

        /// <inheritdoc/>
        public void OnNext(QueryObservation value) => _ = Values.Writer.TryWrite(value);
    }
}
