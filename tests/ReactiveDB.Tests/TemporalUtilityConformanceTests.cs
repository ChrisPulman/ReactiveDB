// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Edge cases for extended temporal functions, IANA zones and utility contracts.</summary>
public sealed class TemporalUtilityConformanceTests
{
    /// <summary>Statistics field reporting whether nulls may occur.</summary>
    private const string HasNull = "has_null";

    /// <summary>Formats and parses extended and nanosecond timestamps.</summary>
    /// <param name="expression">SQL expression.</param>
    /// <param name="expected">Expected text, or null for SQL null.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("strftime(DATE '2024-01-07', '%U %W %I %p %y')", "01 01 12 AM 24")]
    [Arguments("strftime(TIMESTAMP '2024-01-07 13:05:00', '%I %p %-I %x %T %X %% %z|%Z|%h %b %B %a %w %u')", "01 PM 1 2024-01-07 13:05:00 13:05:00 % +00||Jan Jan January Sun 0 7")]
    [Arguments("strftime(TIMESTAMPTZ '2024-01-01 10:11:12+02', '%c')", "2024-01-01 08:11:12")]
    [Arguments("strptime('12000-366', '%Y-%j')::VARCHAR", "12000-12-31 00:00:00")]
    [Arguments("try_strptime('12001-366', '%Y-%j')", null)]
    [Arguments("strptime('12000-01-01 01:02:03 PM', '%Y-%m-%d %I:%M:%S %p')::VARCHAR", "12000-01-01 13:02:03")]
    [Arguments("strptime('12000-01-01 12:00:00 am', '%Y-%m-%d %I:%M:%S %p')::VARCHAR", "12000-01-01 00:00:00")]
    [Arguments("try_strptime('12000-01-01 13:00:00 PM', '%Y-%m-%d %I:%M:%S %p')", null)]
    [Arguments("try_strptime('12000-01-01 01:00:00 XM', '%Y-%m-%d %I:%M:%S %p')", null)]
    [Arguments("strptime('March 5 12000', '%B %-d %Y')::VARCHAR", "12000-03-05 00:00:00")]
    [Arguments("strptime('Mar 5 12000', '%b %-d %Y')::VARCHAR", "12000-03-05 00:00:00")]
    [Arguments("try_strptime('Foo 5 12000', '%b %-d %Y')", null)]
    [Arguments("strptime('69-01-01 00:00:00.5', '%y-%m-%d %H:%M:%S.%n')::VARCHAR", "1969-01-01 00:00:00.5")]
    [Arguments("strptime('68-01-01 00:00:00.000000001', '%y-%m-%d %H:%M:%S.%n')::VARCHAR", "2068-01-01 00:00:00.000000001")]
    [Arguments("strptime('12000-01-01 00:00:00.123', '%x %X.%g')::VARCHAR", "12000-01-01 00:00:00.123")]
    [Arguments("strptime('12000-01-01T00:00:00.123456', '%xT%T.%f')::VARCHAR", "12000-01-01 00:00:00.123456")]
    [Arguments("strptime('12000-01-01 10:00:00 %', '%c %%')::VARCHAR", "12000-01-01 10:00:00")]
    [Arguments("try_strptime('12000-01-01 10:00:00 x', '%c %%')", null)]
    [Arguments("try_strptime('12000-01-01 10:00:00', '%c %%')", null)]
    [Arguments("try_strptime('12000-01-01x', '%Y-%m-%d')", null)]
    [Arguments("try_strptime('12000-01-0', '%Y-%m-%d')", null)]
    [Arguments("try_strptime('12000-01', '%Y-%m-%d')", null)]
    [Arguments("try_strptime('120-01-01', '%Y-%m-%d')", null)]
    [Arguments("try_strptime('12000-01-01 Sat', '%Y-%m-%d %a')", "12000-01-01 00:00:00")]
    [Arguments("try_strptime('12000-01-01 Sun', '%Y-%m-%d %a')", null)]
    [Arguments("try_strptime('12000-01-01 24:00:00', '%c')", null)]
    [Arguments("try_strptime('12000-01-01 00:60:00', '%c')", null)]
    [Arguments("try_strptime('12000-01-01 00:00:60', '%c')", null)]
    [Arguments("try_strptime('12000-001-001', '%Y-%j-%j')", null)]
    [Arguments("try_strptime('12000-01-01 00:00:00.000000000', '%Y-%m-%d %H:%M:%S.%n')", null)]
    [Arguments("strptime('12000-1-5', '%Y-%-m-%-d')::VARCHAR", "12000-01-05 00:00:00")]
    [Arguments("strptime('2024 +01.1234567', '%Y %z.%n')::VARCHAR", "2023-12-31 23:00:00.1234567+00:00")]
    [Arguments("try_strptime('12000-01-01 00:00:00 AM', '%Y-%m-%d %I:%M:%S %p')", null)]
    [Arguments("try_strptime('2024-01-01x', '%Y-%m-%dx%Y')", null)]
    [Arguments("try_strptime('12000-01-01 +01', '%Y-%m-%d %z')::VARCHAR", "11999-12-31 23:00:00+00:00")]
    [Arguments("try_strptime('2024-01-01 x', '%Y-%m-%d %A')", null)]
    [Arguments("try_strptime('2024-01-01 x', '%Y-%m-%d %G')", null)]
    [Arguments("try_strptime('2024-01-01 x', '%Y-%m-%d %V')", null)]
    [Arguments("try_strptime('2024-01-01 x', '%Y-%m-%d %W')", null)]
    [Arguments("try_strptime('2024-01-01 x', '%Y-%m-%d %u')", null)]
    [Arguments("try_strptime('2024-01-01 x', '%Y-%m-%d %w')", null)]
    [Arguments("try_strptime('2024-01-01 x', '%Y-%m-%d %U')", null)]
    [Arguments("try_strptime('2024-01-01 x', '%Y-%m-%d %Z')", null)]
    [Arguments("try_strptime('2024-01-01 x', '%Y-%m-%d %a')", null)]
    [Arguments("try_strptime('2024-01-01 x', '%Y-%m-%d %z')", null)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Formats(string expression, string? expected) =>
        CheckTextAsync($"SELECT {expression} AS v", expected);

    /// <summary>Counts calendar and clock units across extended ranges.</summary>
    /// <param name="expression">SQL expression.</param>
    /// <param name="expected">Expected text, or null for SQL null.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("date_diff('hour', TIMESTAMPTZ '2024-01-01 00:00:00+00', TIMESTAMPTZ '2024-01-01 05:00:00+02')::VARCHAR", "3")]
    [Arguments("date_diff('day', DATE '2000-01-01', DATE '-infinity')", null)]
    [Arguments("date_sub('decade', DATE '2000-01-01', DATE '12000-01-01')::VARCHAR", "1000")]
    [Arguments("date_sub('century', DATE '12000-01-01', DATE '2000-01-01')::VARCHAR", "-100")]
    [Arguments("date_sub('millennium', DATE '2000-01-01', DATE '12000-01-01')::VARCHAR", "10")]
    [Arguments("date_sub('quarter', DATE '2000-01-31', DATE '2000-04-29')::VARCHAR", "0")]
    [Arguments("date_sub('isoyear', DATE '2000-01-01', DATE '2001-01-01')::VARCHAR", "1")]
    [Arguments("date_diff('isoyear', DATE '2021-01-01', DATE '2021-01-04')::VARCHAR", "1")]
    [Arguments("date_diff('quarter', DATE '0001-12-31 BC', DATE '0001-01-01')::VARCHAR", "1")]
    [Arguments("date_diff('decade', DATE '0001-12-31 BC', DATE '0001-01-01')::VARCHAR", "0")]
    [Arguments("date_diff('millennium', DATE '0001-12-31 BC', DATE '1000-01-01')::VARCHAR", "1")]
    [Arguments("date_diff('month', DATE '12000-01-31', DATE '12000-02-01')::VARCHAR", "1")]
    [Arguments("date_diff('week', DATE '12000-01-01', DATE '12000-01-15')::VARCHAR", "2")]
    [Arguments("date_sub('week', DATE '12000-01-01', DATE '12000-01-14')::VARCHAR", "1")]
    [Arguments("date_diff('ns', TIMESTAMP '2024-01-01 00:00:00', TIMESTAMP '2024-01-01 00:00:01')::VARCHAR", "1000000000")]
    [Arguments("date_sub('microsecond', '2024-01-01 00:00:00.000000999'::TIMESTAMP_NS, '2024-01-01 00:00:00.000002'::TIMESTAMP_NS)::VARCHAR", "2")]
    [Arguments("age(DATE '0001-01-01', DATE '0001-12-31 BC')::VARCHAR", "0 months 1 days 0 microseconds")]
    [Arguments("age(TIMESTAMP '2000-01-01 00:00:00', TIMESTAMP '2000-03-01 12:00:00')::VARCHAR", "-2 months 0 days -43200000000 microseconds")]
    [Arguments("date_sub('year', DATE '2000-03-01', DATE '12000-02-29')::VARCHAR", "9999")]
    [Arguments("date_sub('month', DATE '2000-03-01', DATE '2000-01-01')::VARCHAR", "-2")]
    [Arguments("date_diff('century', DATE '1999-12-31', DATE '12000-01-01')::VARCHAR", "101")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Differences(string expression, string? expected) =>
        CheckTextAsync($"SELECT {expression} AS v FROM range(1)", expected);

    /// <summary>Buckets extended values and converts through IANA zones.</summary>
    /// <param name="expression">SQL expression.</param>
    /// <param name="expected">Expected text, or null for SQL null.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("try_strptime('12000-01-01 UTC', '%Y-%m-%d %Z')::VARCHAR", "12000-01-01 00:00:00+00:00")]
    [Arguments("time_bucket(INTERVAL '1 hour', TIMESTAMPTZ '2024-01-01 10:30:00+00')::VARCHAR", "2024-01-01 10:00:00+00:00")]
    [Arguments("time_bucket(INTERVAL '2 months', TIMESTAMP '12000-04-20 00:00:00', TIMESTAMP '11999-01-15 00:00:00')::VARCHAR", "12000-03-01 00:00:00")]
    [Arguments("time_bucket(INTERVAL '1 day', DATE '0001-12-31 BC', INTERVAL '12 hours')::VARCHAR", "0001-12-30 BC")]
    [Arguments("timezone('UTC', TIMESTAMPTZ '2024-01-01 00:00:00+00')::VARCHAR", "2024-01-01 00:00:00")]
    [Arguments("timezone('Asia/Kolkata', DATE '2024-01-01')::VARCHAR", "2023-12-31 18:30:00+00:00")]
    [Arguments("timezone('America/New_York', TIMESTAMP '2024-03-10 02:30:00')::VARCHAR", "2024-03-10 07:30:00+00:00")]
    [Arguments("timezone('Europe/London', TIMESTAMP '2024-07-01 12:00:00')::VARCHAR", "2024-07-01 11:00:00+00:00")]
    [Arguments("timezone('Australia/Sydney', TIMESTAMPTZ '2024-07-15 00:00:00+00')::VARCHAR", "2024-07-15 10:00:00")]
    [Arguments("timezone('america/new_york', TIMESTAMPTZ 'infinity')::VARCHAR", "infinity")]
    [Arguments("try_strptime('1950-01-01 America/New_York', '%Y-%m-%d %Z')::VARCHAR", "1950-01-01 05:00:00+00:00")]
    [Arguments("timezone('America/New_York', TIMESTAMP '1950-01-01 00:00:00')::VARCHAR", "1950-01-01 05:00:00+00:00")]
    [Arguments("timezone('America/New_York', TIMESTAMPTZ '1950-01-01 00:00:00+00')::VARCHAR", "1949-12-31 19:00:00")]
    [Arguments("timezone('Pacific/Apia', TIMESTAMP '2011-12-30 12:00:00')::VARCHAR", "2011-12-30 22:00:00+00:00")]
    [Arguments("timezone('Pacific/Apia', TIMESTAMPTZ '2011-12-30 22:00:00+00')::VARCHAR", "2011-12-31 12:00:00")]
    [Arguments("timezone('US/Eastern', TIMESTAMPTZ '2024-07-04 16:00:00+00')::VARCHAR", "2024-07-04 12:00:00")]
    [Arguments("strptime('2024-01-02 EST', '%Y-%m-%d %Z')::VARCHAR", "2024-01-02 05:00:00+00:00")]
    [Arguments("try_strptime('2024-01-02 Mars/Base', '%Y-%m-%d %Z')", null)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task BucketsAndZones(string expression, string? expected) =>
        CheckTextAsync($"SELECT {expression} AS v FROM (VALUES (1)) t(x)", expected);

    /// <summary>Rejects unsupported temporal, zone and utility operands.</summary>
    /// <param name="expression">Invalid SQL expression.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("strftime(DATE '2024-01-01', '%-a')")]
    [Arguments("strftime(DATE '2024-01-01', '%q')")]
    [Arguments("date_diff('day', TIMESTAMPTZ '2024-01-01 00:00:00+00', TIMESTAMP '2024-01-01 00:00:00')")]
    [Arguments("date_diff('day', 1, 2)")]
    [Arguments("age(TIMESTAMP 'infinity', TIMESTAMP '2000-01-01 00:00:00')")]
    [Arguments("age(TIMESTAMP '2000-01-01 00:00:00', DATE '-infinity')")]
    [Arguments("age(TIME '01:00:00', TIME '02:00:00')")]
    [Arguments("age(TIMESTAMP '2000-01-01 00:00:00', TIME '02:00:00')")]
    [Arguments("age(TIMESTAMPTZ '2000-01-01 00:00:00+00', TIMESTAMP '2000-01-01 00:00:00')")]
    [Arguments("time_bucket(INTERVAL '1 day', TIMESTAMP '2024-01-01 00:00:00', TIMESTAMP 'infinity')")]
    [Arguments("timezone('Mars/Base', TIMESTAMP '2024-01-01 00:00:00')")]
    [Arguments("timezone(1, TIMESTAMP '2024-01-01 00:00:00')")]
    [Arguments("timezone('UTC', 1)")]
    [Arguments("icu_sort_key('a', 'xx_XX')")]
    [Arguments("icu_sort_key(1, 'nocase')")]
    [Arguments("icu_sort_key('a')")]
    [Arguments("sleep_ms(-1)")]
    [Arguments("sleep_ms(60001)")]
    [Arguments("sleep_ms(1.5)")]
    [Arguments("get_block_size('other')")]
    [Arguments("get_block_size(1)")]
    [Arguments("strftime(DATE '2024-01-01', '%!')")]
    [Arguments("strftime(DATE '2024-01-01', '%E')")]
    [Arguments("strftime(DATE '2024-01-01', '%Q')")]
    [Arguments("strftime(DATE '2024-01-01', '%[')")]
    [Arguments("strftime(DATE '2024-01-01', '%i')")]
    [Arguments("strftime(DATE '2024-01-01', '%o')")]
    [Arguments("strftime(DATE '2024-01-01', '%r')")]
    [Arguments("strftime(DATE '2024-01-01', '%v')")]
    [Arguments("strftime(DATE '2024-01-01', '%{')")]
    public async Task Rejects(string expression) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {expression}", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();

    /// <summary>Rejects infinite, mixed, stalled and malformed temporal series in both forms.</summary>
    /// <param name="arguments">Series arguments.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("TIMESTAMP 'infinity', TIMESTAMP '2024-01-02', INTERVAL '1 day'")]
    [Arguments("TIMESTAMPTZ '2024-01-01 00:00:00+00', TIMESTAMP '2024-01-02', INTERVAL '1 day'")]
    [Arguments("'2024-01-01'::TIMESTAMP_S, '2024-01-02'::TIMESTAMP_S, INTERVAL '1 microsecond'")]
    [Arguments("TIMESTAMP '2024-01-01', TIMESTAMP '2024-03-01', INTERVAL '1 month -31 days'")]
    public async Task RejectsSeries(string arguments)
    {
        var snapshot = new Database().Current;
        await Assert.That(async () => await snapshot.QuerySql($"SELECT * FROM generate_series({arguments}) t(v)", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        await Assert.That(async () => await snapshot.QuerySql($"SELECT generate_series({arguments})", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }

    /// <summary>Series keep the start's temporal unit in their declared type and stop before an unrepresentable step.</summary>
    /// <param name="start">Start expression.</param>
    /// <param name="stop">Stop expression.</param>
    /// <param name="expected">Declared type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("TIMESTAMPTZ '2024-01-01 00:00:00+00'", "TIMESTAMPTZ '2024-01-02 00:00:00+00'", "TIMESTAMP WITH TIME ZONE")]
    [Arguments("'2024-01-01'::TIMESTAMP_NS", "'2024-01-02'::TIMESTAMP_NS", "TIMESTAMP_NS")]
    [Arguments("'2024-01-01'::TIMESTAMP_MS", "'2024-01-02'::TIMESTAMP_MS", "TIMESTAMP_MS")]
    [Arguments("'2024-01-01'::TIMESTAMP_S", "'2024-01-02'::TIMESTAMP_S", "TIMESTAMP_S")]
    [Arguments("DATE '2024-01-01'", "DATE '2024-01-02'", "TIMESTAMP")]
    public async Task SeriesTypes(string start, string stop, string expected)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync($"CREATE TABLE s AS SELECT * FROM generate_series({start}, {stop}, INTERVAL '1 day') t(v)", CancellationToken.None);
        var schema = await db.Current.QuerySql("SELECT type FROM pragma_table_info('s')", CancellationToken.None).SingleAsync();
        await Assert.That(schema["type"]).IsEqualTo(expected);
        var ordinal = await db.Current.QuerySql($"SELECT count(*) AS n FROM generate_series({start}, {stop}, INTERVAL '1 day') WITH ORDINALITY t(v, n)", CancellationToken.None).SingleAsync();
        const long days = 2;
        await Assert.That(ordinal["n"]).IsEqualTo(days);
        const string bounds = "TIMESTAMP '294000-01-01 00:00', TIMESTAMP '294000-06-01 00:00', INTERVAL '1000 years'";
        var overflow = await db.Current.QuerySql($"SELECT count(*) AS n FROM generate_series({bounds}) t(v)", CancellationToken.None).SingleAsync();
        await Assert.That(overflow["n"]).IsEqualTo(1L);
        var list = await db.Current.QuerySql($"SELECT len(range({bounds})) AS n", CancellationToken.None).SingleAsync();
        await Assert.That(list["n"]).IsEqualTo(1L);
    }

    /// <summary>Reports bound statistics with explicit unknown fields.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Statistics()
    {
        var snapshot = new Database().Current;
        var literal = (IReadOnlyDictionary<string, object?>)(await snapshot.QuerySql("SELECT stats(7) AS s", CancellationToken.None).SingleAsync())["s"]!;
        await Assert.That(literal["min"]).IsEqualTo("7");
        await Assert.That(literal["max"]).IsEqualTo("7");
        await Assert.That((bool)literal[HasNull]!).IsFalse();
        await Assert.That((bool)literal["has_no_null"]!).IsTrue();
        var missing = (IReadOnlyDictionary<string, object?>)(await snapshot.QuerySql("SELECT stats(NULL) AS s", CancellationToken.None).SingleAsync())["s"]!;
        await Assert.That(missing["min"]).IsNull();
        await Assert.That((bool)missing[HasNull]!).IsTrue();
        var column = (IReadOnlyDictionary<string, object?>)(await snapshot.QuerySql("SELECT stats(CAST(v AS BIGINT)) AS s FROM (VALUES (1)) t(v)", CancellationToken.None).SingleAsync())["s"]!;
        await Assert.That(column["type"]).IsEqualTo("BIGINT");
        await Assert.That(column["min"]).IsNull();
        await Assert.That(column[HasNull]).IsNull();
        await Assert.That(column["has_no_null"]).IsNull();
    }

    /// <summary>Orders managed sort keys exactly as their collation compares text.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SortKeys()
    {
        var row = await new Database().Current.QuerySql(
            "SELECT icu_sort_key('é', 'noaccent') AS a, icu_sort_key('E', 'nocase.noaccent') AS b, icu_sort_key('b', 'binary') AS c, icu_sort_key('a', NULL) AS d",
            CancellationToken.None).SingleAsync();
        await Assert.That((byte[])row["a"]!).IsEquivalentTo(new byte[] { 1, (byte)'e' });
        await Assert.That((byte[])row["b"]!).IsEquivalentTo(new byte[] { 1, (byte)'e' });
        await Assert.That(((byte[])row["c"]!)[1]).IsEqualTo((byte)'b');
        await Assert.That(row["d"]).IsNull();
    }

    /// <summary>Delays stop at query cancellation and environment access is denied to database sessions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SleepAndEnvironment()
    {
        var snapshot = new Database().Current;
        const int bound = TestHangGuard.Seconds;
        using var cancellation = new CancellationTokenSource();
        var sleep = Task.Run(() =>
        {
            var previous = SynchronizationContext.Current;
            try
            {
                SynchronizationContext.SetSynchronizationContext(new CancelOnSleep(cancellation));
                return snapshot.QuerySql("SELECT sleep_ms(60000)", cancellation.Token).ToArrayAsync().AsTask();
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(previous);
            }
        });
        await Assert.That(async () => await sleep.WaitAsync(TimeSpan.FromSeconds(bound))).Throws<OperationCanceledException>();
        await Assert.That(cancellation.IsCancellationRequested).IsTrue();
        var nulls = await snapshot.QuerySql("SELECT sleep_ms(NULL) AS s, get_block_size(NULL) AS b", CancellationToken.None).SingleAsync();
        await Assert.That(nulls["s"]).IsNull();
        await Assert.That(nulls["b"]).IsNull();
        await Assert.That(async () => await snapshot.QuerySql("SELECT getenv('PATH')", CancellationToken.None).ToArrayAsync()).Throws<UnauthorizedAccessException>();
        var db = new Database();
        await Assert.That(async () => await db.ExecuteSqlAsync("CREATE TABLE b AS SELECT get_block_size('reactivedb') AS b", CancellationToken.None)).Throws<FormatException>();
        _ = await db.ExecuteSqlAsync("CREATE TABLE s AS SELECT sleep_ms(0) AS s", CancellationToken.None);
        await Assert.That(async () => await db.ExecuteSqlAsync("UPDATE s SET s = get_block_size('reactivedb')", CancellationToken.None)).Throws<FormatException>();
        var first = await db.Current.QuerySql("SELECT sleep_ms(0) AS s FROM range(3)", CancellationToken.None).FirstAsync();
        await Assert.That(first["s"]).IsNull();
        var bare = new DatabaseSnapshot(0, System.Collections.Immutable.ImmutableDictionary<string, ITableState>.Empty);
        var unbacked = await bare.QuerySql("SELECT get_block_size('reactivedb') AS b", CancellationToken.None).SingleAsync();
        await Assert.That(unbacked["b"]).IsNull();
        _ = await db.WriteAsync(
            static async (transaction, token) =>
            {
                var staged = await transaction.QuerySql("SELECT get_block_size('REACTIVEDB') AS b, sleep_ms(0) AS s", token).SingleAsync(token);
                await Assert.That(staged["b"]).IsNull();
            },
            CancellationToken.None);
    }

    /// <summary>Reports the page size of the current checkpoint format, or null for formats without fixed blocks.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BlockSizes()
    {
        var directory = Directory.CreateTempSubdirectory();
        var token = CancellationToken.None;
        try
        {
            await using var file = await DatabaseFile.OpenAsync(Path.Combine(directory.FullName, "blocks.dbrx"), new(), token);
            await Assert.That(await BlockSizeAsync(file)).IsNull();
            _ = await file.ExecuteSqlAsync("CREATE TABLE t (id INTEGER PRIMARY KEY)", token);
            await Assert.That(await BlockSizeAsync(file)).IsNull();
            await file.CheckpointPagedAsync(token);
            const long paged = 4096;
            const long format3 = 16_384;
            await Assert.That(await BlockSizeAsync(file)).IsEqualTo(paged);
            await file.CheckpointFormat3Async(token);
            await Assert.That(await BlockSizeAsync(file)).IsEqualTo(format3);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Checks the text of a single scalar result.</summary>
    /// <param name="sql">Query returning one column named v.</param>
    /// <param name="expected">Expected text, or null for SQL null.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckTextAsync(string sql, string? expected)
    {
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["v"] is null ? null : SqlMath.Text(row["v"]!)).IsEqualTo(expected);
    }

    /// <summary>Reads the block size reported for a database file.</summary>
    /// <param name="file">Open database.</param>
    /// <returns>Block size or null.</returns>
    private static async Task<object?> BlockSizeAsync(DatabaseFile file) =>
        (await file.Current.QuerySql("SELECT get_block_size('reactivedb') AS b", CancellationToken.None).SingleAsync())["b"];

    /// <summary>Cancels at the actual wait, after the query has entered sleep_ms.</summary>
    [System.Diagnostics.DebuggerDisplay("Cancelled = {_source.IsCancellationRequested}")]
    private sealed class CancelOnSleep : SynchronizationContext
    {
        /// <summary>Cancellation for the running statement.</summary>
        private readonly CancellationTokenSource _source;

        /// <summary>Initializes a new instance of the <see cref="CancelOnSleep"/> class.</summary>
        /// <param name="source">Statement cancellation.</param>
        internal CancelOnSleep(CancellationTokenSource source)
        {
            _source = source;
            SetWaitNotificationRequired();
        }

        /// <inheritdoc/>
        public override int Wait(IntPtr[] waitHandles, bool waitAll, int millisecondsTimeout)
        {
            const int sleepMilliseconds = 60_000;
            if (millisecondsTimeout == sleepMilliseconds)
            {
                _source.Cancel();
            }

            return base.Wait(waitHandles, waitAll, millisecondsTimeout);
        }
    }
}
