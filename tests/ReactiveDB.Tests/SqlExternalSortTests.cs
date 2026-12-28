// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.Tests;

/// <summary>Verifies stable external sorts and their resource lifetime.</summary>
public sealed class SqlExternalSortTests
{
    /// <summary>Small budget used for the acceptance series.</summary>
    private const int SeriesBudget = 262_144;

    /// <summary>Budget that creates several runs even for short inputs.</summary>
    private const int MergeBudget = 32_768;

    /// <summary>Enough temporary space for all phases of the short-input sort.</summary>
    private const int MergeSpillQuota = 2_000_000;

    /// <summary>Number of entries in the short-input sort.</summary>
    private const int ShortInputSize = 512;

    /// <summary>Full series size in the acceptance criterion.</summary>
    private const int SeriesSize = 100_000;

    /// <summary>Pattern for a query's spill files.</summary>
    private const string SpillFilePattern = "*.tmp";

    /// <summary>Sorts every row of the OPTIMIZER-11 series with a small session budget.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SeriesSpillsAndReturnsEveryRow()
    {
        using var directory = new SpillDirectory();
        var database = new Database();
        await Configure(database, directory, SeriesBudget);
        var count = 0;
        await using (var rows = database.Current.QuerySql("SELECT i FROM range(100000) t(i) ORDER BY i DESC", default).GetAsyncEnumerator())
        {
            await Assert.That(await rows.MoveNextAsync()).IsTrue();
            await Assert.That(Directory.GetFiles(directory.Path, SpillFilePattern, SearchOption.AllDirectories)).IsNotEmpty();
            var correct = true;
            do
            {
                correct &= (long)rows.Current["i"]! == SeriesSize - 1L - count;
                count++;
            }
            while (await rows.MoveNextAsync());

            await Assert.That(correct).IsTrue();
        }

        await Assert.That(count).IsEqualTo(SeriesSize);
        await Assert.That(Directory.GetFileSystemEntries(directory.Path)).IsEmpty();
    }

    /// <summary>Releases accounting and files after early disposal or cancellation while reading the final run.</summary>
    /// <param name="cancel">Whether to cancel before the following row.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task FinalRunReleasesAllResources(bool cancel)
    {
        using var resources = new SqlQueryResources(MergeBudget, MergeSpillQuota);
        using var statement = new CancellationTokenSource();
        using var cancellation = new CancellationTokenSource();
        var sort = new SqlExternalSort(resources, [new("key", false, false)], ShortInputSize);
        await using (var rows = sort.PageAsync(Input(ShortInputSize), 0, int.MaxValue, false, statement.Token).GetAsyncEnumerator(cancellation.Token))
        {
            await Assert.That(await rows.MoveNextAsync()).IsTrue();
            await Assert.That(resources.SpillBytesWritten).IsGreaterThan(0L);
            await Assert.That(resources.OwnedSpillFileCount).IsEqualTo(1);
            await Assert.That(resources.PeakMemoryReservedBytes).IsLessThanOrEqualTo(resources.MemoryBudgetBytes);
            if (cancel)
            {
                await cancellation.CancelAsync();
                await Assert.That(async () => await rows.MoveNextAsync()).Throws<OperationCanceledException>();
                await Clean(resources);
            }
        }

        await Clean(resources);
    }

    /// <summary>A corrupt later frame faults the enumeration and releases the final run and its reader reservation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CorruptFinalFrameReleasesAllResources()
    {
        const int frameLengthBytes = sizeof(int);
        using var resources = new SqlQueryResources(MergeBudget, MergeSpillQuota);
        var sort = new SqlExternalSort(resources, [new("key", false, false)], ShortInputSize);
        await using var page = sort.PageAsync(Input(ShortInputSize), 0, ShortInputSize, false, default).GetAsyncEnumerator();
        await Assert.That(await page.MoveNextAsync()).IsTrue();
        using var files = OwnedFiles(resources).Values.GetEnumerator();
        await Assert.That(files.MoveNext()).IsTrue();
        var stream = files.Current;
        var position = stream.Position;
        stream.Position += frameLengthBytes;
        stream.WriteByte(byte.MaxValue);
        stream.Position = position;
        await Assert.That(async () => await page.MoveNextAsync()).Throws<InvalidDataException>();
        await Clean(resources);
    }

    /// <summary>Reports the physical sort and run traffic while preserving exact results and cleanup.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExplainAnalyzeReportsSpillTraffic()
    {
        using var directory = new SpillDirectory();
        var database = new Database();
        await Configure(database, directory, MergeBudget);
        const string sql = "SELECT i FROM range(512) t(i) ORDER BY i DESC";
        var plan = await database.Current.QuerySql($"EXPLAIN {sql}", default).ToArrayAsync();
        await Assert.That(Metric(plan, "sort")).IsEqualTo("spill-capable");
        await Assert.That(Directory.GetFileSystemEntries(directory.Path)).IsEmpty();
        var result = await database.Current.QuerySql($"EXPLAIN ANALYZE {sql}", default).ToArrayAsync();
        var spill = Metric(result, "spill_bytes_written");
        await Assert.That(long.Parse(spill, System.Globalization.CultureInfo.InvariantCulture)).IsGreaterThan(0L);
        await Assert.That(Directory.GetFileSystemEntries(directory.Path)).IsEmpty();
    }

    /// <summary>Exhausts a budget without leaking reserved memory or files.</summary>
    /// <param name="memory">Retained byte limit.</param>
    /// <param name="disk">Temporary byte limit.</param>
    /// <param name="rowLimit">Retained row limit.</param>
    /// <param name="setting">Setting named in the error.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(256L, 100_000L, 1_000, "query_memory_bytes")]
    [Arguments((long)MergeBudget, (long)ShortInputSize, 1_000, "query_spill_bytes")]
    [Arguments((long)MergeBudget, 100_000L, 3, "buffer_max_rows")]
    public async Task LimitFailureReleasesAllResources(long memory, long disk, int rowLimit, string setting)
    {
        using var resources = new SqlQueryResources(memory, disk);
        var sort = new SqlExternalSort(resources, [new("key", false, false)], rowLimit);
        await using var rows = sort.PageAsync(Input(ShortInputSize), 0, ShortInputSize, false, default).GetAsyncEnumerator();
        var error = await Assert.That(async () => await rows.MoveNextAsync()).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).Contains(setting);
        await Clean(resources);
    }

    /// <summary>Preserves NULL placement, peer expansion, stable ties and projection under spill.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TablePageMatchesUnbudgetedSql()
    {
        const int memory = 64_000;
        using var directory = new SpillDirectory();
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE sort_items (i BIGINT, label VARCHAR)", default);
        _ = await database.ExecuteSqlAsync("INSERT INTO sort_items SELECT i, CASE WHEN i % 7 = 0 THEN NULL ELSE 'a' END FROM range(256) t(i)", default);
        const string sql = "SELECT i + 2 AS adjusted, label FROM sort_items WHERE i > 0 ORDER BY label NULLS FIRST OFFSET 3 ROWS FETCH NEXT 4 ROWS WITH TIES";
        var expected = await database.Current.QuerySql(sql, default).Select(static row => (row["adjusted"], row["label"])).ToArrayAsync();
        await Configure(database, directory, memory);
        var actual = await database.Current.QuerySql(sql, default).Select(static row => (row["adjusted"], row["label"])).ToArrayAsync();
        await Assert.That(actual.SequenceEqual(expected)).IsTrue();
        await Assert.That(Directory.GetFileSystemEntries(directory.Path)).IsEmpty();
    }

    /// <summary>Spills generated projections without evaluating their ordering values twice.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GeneratedOrderKeepsItsProjectionAndOtherSortKey()
    {
        using var directory = new SpillDirectory();
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE SEQUENCE spill_ids START 1", default);
        await Configure(database, directory, MergeBudget);
        const string sql = "SELECT nextval('spill_ids') AS id FROM range(512) t(i) ORDER BY id DESC, i";
        const string counter = "SELECT currval('spill_ids') AS id";
        var rows = await database.ExecuteReturningAsync(sql, default);

        await Assert.That(rows.Count).IsEqualTo(ShortInputSize);
        for (var index = 0; index < rows.Count; index++)
        {
            await Assert.That(rows[index]["id"]).IsEqualTo((object)(ShortInputSize - (long)index));
        }

        var current = await database.Current.QuerySql(counter, default).SingleAsync();
        await Assert.That(current["id"]).IsEqualTo((object)(long)ShortInputSize);
        await Assert.That(Directory.GetFileSystemEntries(directory.Path)).IsEmpty();

        _ = await database.ExecuteSqlAsync("SET query_spill_bytes = 24", default);
        var error = await Assert.That(async () => await database.ExecuteReturningAsync(sql, default)).Throws<InvalidOperationException>();
        await Assert.That(error!.Message).Contains("query_spill_bytes");
        var afterFailure = await database.Current.QuerySql(counter, default).SingleAsync();
        await Assert.That(afterFailure["id"]).IsEqualTo((object)(long)ShortInputSize);
        await Assert.That(Directory.GetFileSystemEntries(directory.Path)).IsEmpty();
    }

    /// <summary>Disposing a budgeted SQL cursor closes its run and a later quota failure cleans up before yielding.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BudgetedSqlReleasesRunsOnEarlyDisposeAndQuotaFailure()
    {
        using var directory = new SpillDirectory();
        var database = new Database();
        await Configure(database, directory, MergeBudget);
        const string sql = "SELECT i FROM range(512) t(i) ORDER BY i DESC";
        await using (var page = database.Current.QuerySql(sql, default).GetAsyncEnumerator())
        {
            await Assert.That(await page.MoveNextAsync()).IsTrue();
            await Assert.That(page.Current["i"]).IsEqualTo((object)(ShortInputSize - 1L));
            await Assert.That(Directory.GetFiles(directory.Path, SpillFilePattern, SearchOption.AllDirectories)).IsNotEmpty();
        }

        await Assert.That(Directory.GetFileSystemEntries(directory.Path)).IsEmpty();
        _ = await database.ExecuteSqlAsync("SET query_spill_bytes = 24", default);
        await using (var limited = database.Current.QuerySql(sql, default).GetAsyncEnumerator())
        {
            var error = await Assert.That(async () => await limited.MoveNextAsync()).Throws<InvalidOperationException>();
            await Assert.That(error!.Message).Contains("query_spill_bytes");
            await Assert.That(Directory.GetFiles(directory.Path, SpillFilePattern, SearchOption.AllDirectories)).IsEmpty();
        }

        await Assert.That(Directory.GetFileSystemEntries(directory.Path)).IsEmpty();
    }

    /// <summary>Cancels statement and consumer tokens independently after spill has begun.</summary>
    /// <param name="consumer">Whether cancellation is supplied by the consumer.</param>
    /// <param name="both">Whether statement and consumer tokens are both supplied.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(true, false)]
    [Arguments(false, true)]
    [Arguments(true, true)]
    public async Task SeriesCancellationReleasesSpillFiles(bool consumer, bool both)
    {
        const int timeoutSeconds = TestHangGuard.Seconds;
        using var directory = new SpillDirectory();
        var database = new Database();
        await Configure(database, directory, SeriesBudget);
        using var cancellation = new CancellationTokenSource();
        using var other = new CancellationTokenSource();
        var inactive = both ? other.Token : default;
        var source = database.Current.QuerySql("SELECT i FROM range(1000000000) t(i) ORDER BY i DESC", consumer ? inactive : cancellation.Token);
        await using var rows = source.GetAsyncEnumerator(consumer ? cancellation.Token : inactive);
        var move = Task.Run(async () => await rows.MoveNextAsync());
        try
        {
            using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(timeoutSeconds));
            while (Directory.GetFileSystemEntries(directory.Path).Length == 0 && !move.IsCompleted)
            {
                deadline.Token.ThrowIfCancellationRequested();
                await Task.Yield();
            }
        }
        finally
        {
            await cancellation.CancelAsync();
            await Assert.That(async () => await move).Throws<OperationCanceledException>();
        }

        await Assert.That(Directory.GetFileSystemEntries(directory.Path)).IsEmpty();
    }

    /// <summary>Invalid settings keep the last valid values and RESET restores defaults.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidSettingsKeepPreviousValues()
    {
        const int memory = 65_536;
        const long disk = 2_147_483_648;
        using var directory = new SpillDirectory();
        var database = new Database();
        await Configure(database, directory, memory);
        _ = await database.ExecuteSqlAsync("SET query_spill_bytes = 2147483648", default);
        await Assert.That(async () => await database.ExecuteSqlAsync("SET query_memory_bytes = 0", default)).Throws<FormatException>();
        await Assert.That(async () => await database.ExecuteSqlAsync("SET query_spill_bytes = 9223372036854775808", default)).Throws<FormatException>();
        await Assert.That(async () => await database.ExecuteSqlAsync("SET query_spill_directory = 'relative'", default)).Throws<FormatException>();
        const string sql = "SELECT current_setting('query_memory_bytes') AS m, current_setting('query_spill_bytes') AS s, current_setting('query_spill_directory') AS d";
        var settings = await database.Current.QuerySql(sql, default).ToArrayAsync();
        await Assert.That(settings[0]["m"]).IsEqualTo((object)(long)memory);
        await Assert.That(settings[0]["s"]).IsEqualTo((object)disk);
        await Assert.That(settings[0]["d"]).IsEqualTo((object)directory.Path);
        _ = await database.ExecuteSqlAsync("RESET query_memory_bytes", default);
        _ = await database.ExecuteSqlAsync("RESET query_spill_bytes", default);
        _ = await database.ExecuteSqlAsync("RESET query_spill_directory", default);
        settings = await database.Current.QuerySql(sql, default).ToArrayAsync();
        await Assert.That(settings[0]["m"]).IsEqualTo((object)long.MaxValue);
        await Assert.That(settings[0]["s"]).IsEqualTo((object)(1L << 30));
        await Assert.That(settings[0]["d"]).IsEqualTo((object)Path.GetTempPath());
    }

    /// <summary>Accesses the active file handle for deterministic corruption injection.</summary>
    /// <param name="resources">Query account.</param>
    /// <returns>Live spill handles.</returns>
    [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_spillFiles")]
    private static extern ref Dictionary<string, FileStream> OwnedFiles(SqlQueryResources resources);

    /// <summary>Reads one named field from an EXPLAIN result.</summary>
    /// <param name="rows">Reported metrics.</param>
    /// <param name="key">Requested metric name.</param>
    /// <returns>Metric value, or an empty string if absent.</returns>
    private static string Metric(IReadOnlyDictionary<string, object?>[] rows, string key)
    {
        foreach (var row in rows)
        {
            if (Equals(row["explain_key"], key))
            {
                return (string)row["explain_value"]!;
            }
        }

        return string.Empty;
    }

    /// <summary>Applies the memory budget and an isolated spill directory.</summary>
    /// <param name="database">Database with the session to configure.</param>
    /// <param name="directory">Temporary spill root.</param>
    /// <param name="memory">Budget in bytes.</param>
    /// <returns>Test setup completion.</returns>
    private static async Task Configure(Database database, SpillDirectory directory, int memory)
    {
        _ = await database.ExecuteSqlAsync($"SET query_memory_bytes = {memory}", default);
        var path = directory.Path.Replace("'", "''", StringComparison.Ordinal);
        _ = await database.ExecuteSqlAsync($"SET query_spill_directory = '{path}'", default);
    }

    /// <summary>Generates deterministic entries in reverse key order.</summary>
    /// <param name="count">Number of entries.</param>
    /// <param name="token">Test cancellation.</param>
    /// <returns>Sort input.</returns>
    private static async IAsyncEnumerable<SqlSortEntry> Input(int count, [EnumeratorCancellation] CancellationToken token = default)
    {
        await Task.Yield();
        for (var index = 0; index < count; index++)
        {
            token.ThrowIfCancellationRequested();
            yield return new(index, [count - index], index);
        }
    }

    /// <summary>Checks current accounting without disposing the owning manager.</summary>
    /// <param name="resources">Account to check.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task Clean(SqlQueryResources resources)
    {
        await Assert.That(resources.MemoryReservedBytes).IsEqualTo(0L);
        await Assert.That(resources.SpillReservedBytes).IsEqualTo(0L);
        await Assert.That(resources.OwnedSpillFileCount).IsEqualTo(0);
    }

    /// <summary>Isolates each test's temporary files.</summary>
    private sealed class SpillDirectory : IDisposable
    {
        /// <summary>Gets the temporary spill root.</summary>
        internal string Path { get; } = Directory.CreateTempSubdirectory("reactivedb-sort-tests-").FullName;

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Dispose() => Directory.Delete(Path, true);
    }
}
