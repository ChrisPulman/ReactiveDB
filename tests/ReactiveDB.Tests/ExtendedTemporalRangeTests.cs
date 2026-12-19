// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises checked casts, calendar boundaries and durable recovery.</summary>
public sealed class ExtendedTemporalRangeTests
{
    /// <summary>Formats both extended and ordinary CLR values through the SQL cast path.</summary>
    /// <param name="expression">Input SQL expression.</param>
    /// <param name="expected">Canonical result text.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("DATE '0001-12-31 BC' + 1", "0001-01-01")]
    [Arguments("DATE '9999-12-31' + 1", "10000-01-01")]
    [Arguments("make_date(0,2,29)", "0001-02-29 BC")]
    [Arguments("TIMESTAMP '12000-01-31 04:05:06' + INTERVAL '1 month'", "12000-02-29 04:05:06")]
    [Arguments("TIMESTAMPTZ '10000-01-01 01:15:00+02:30'", "9999-12-31 22:45:00+00:00")]
    [Arguments("TIMESTAMP 'infinity' - INTERVAL '1 month'", "infinity")]
    [Arguments("DATE '-infinity' + 7", "-infinity")]
    [Arguments("'1969-12-31 23:59:59.999999999'::TIMESTAMP_NS::TIMESTAMP_MS", "1969-12-31 23:59:59.999")]
    [Arguments("date_trunc('month', '12000-02-29 05:00:00'::TIMESTAMP_S)", "12000-02-01 00:00:00")]
    [Arguments("TIME '24:00:00' + INTERVAL '1 hour'", "01:00:00")]
    [Arguments("TIMESTAMPTZ '2024-01-31 00:00:00+00' + INTERVAL '1 month'", "2024-02-29 00:00:00+00:00")]
    [Arguments("TIMESTAMPTZ '10001-01-01 00:00:00+00' + INTERVAL '1 month'", "10001-02-01 00:00:00+00:00")]
    [Arguments("DATE '2024-01-01' + TIME '24:00:00'", "2024-01-02 00:00:00")]
    [Arguments("TIME '12:00:00' + DATE '2024-01-01'", "2024-01-01 12:00:00")]
    [Arguments("DATE 'infinity' + TIME '12:00:00'", "infinity")]
    [Arguments("DATE '12000-01-01' + TIME '12:00:00'", "12000-01-01 12:00:00")]
    [Arguments("date_trunc('day', TIMESTAMP 'infinity')", "infinity")]
    [Arguments("date_trunc('week', TIMESTAMP '-infinity')", "-infinity")]
    [Arguments("date_trunc('month', TIMESTAMPTZ '2024-05-05 10:00:00+02')", "2024-05-01 00:00:00+00:00")]
    [Arguments("date_trunc('millennium', TIMESTAMPTZ '2024-05-05 10:00:00+02')", "2000-01-01 00:00:00+00:00")]
    [Arguments("date_trunc('decade', TIMESTAMP '12024-05-05 10:00:00')", "12020-01-01 00:00:00")]
    [Arguments("date_trunc('week', TIMESTAMPTZ '2024-05-05 10:00:00+00')", "2024-04-29 00:00:00+00:00")]
    [Arguments("date_trunc('yearweek', TIMESTAMPTZ '2024-05-05 10:00:00+00')", "2024-04-29 00:00:00+00:00")]
    [Arguments("date_trunc('isoyear', TIMESTAMPTZ '2024-05-05 10:00:00+00')", "2024-01-01 00:00:00+00:00")]
    [Arguments("date_trunc('dow', TIMESTAMPTZ '2024-05-05 10:00:00+00')", "2024-05-05 00:00:00+00:00")]
    [Arguments("timezone('UTC', TIMESTAMP '12000-01-01 00:00:00')", "12000-01-01 00:00:00+00:00")]
    [Arguments("timezone('UTC', TIMESTAMPTZ '12000-01-01 00:00:00+00')", "12000-01-01 00:00:00")]
    [Arguments("timezone('UTC', TIMESTAMP 'infinity')", "infinity")]
    [Arguments("timezone('UTC', TIMESTAMPTZ '-infinity')", "-infinity")]
    [Arguments("CAST(TIMESTAMP '12000-01-01 10:11:12' AS TIME)", "10:11:12")]
    [Arguments("CAST('2024-01-01 10:11:12.123456789'::TIMESTAMP_NS AS TIME)", "10:11:12.123456")]
    [Arguments("CAST(TIMESTAMP 'infinity' AS DATE)", "infinity")]
    [Arguments("CAST(TIMESTAMP '-infinity' AS TIMESTAMP_S)", "-infinity")]
    [Arguments("CAST('2024-01-01 (BC)' AS DATE)", "2024-01-01 BC")]
    [Arguments("CAST('2024-01-01 AD' AS DATE)", "2024-01-01")]
    [Arguments("CAST('2024-01-01 10:00' AS TIMESTAMP)", "2024-01-01 10:00:00")]
    [Arguments("CAST('2024-01-01 10:00:00Z' AS TIMESTAMPTZ)", "2024-01-01 10:00:00+00:00")]
    [Arguments("CAST('2024-01-01 10:00:00+0530' AS TIMESTAMPTZ)", "2024-01-01 04:30:00+00:00")]
    [Arguments("CAST('2024-01-01 10:00:00-05' AS TIMESTAMPTZ)", "2024-01-01 15:00:00+00:00")]
    [Arguments("CAST('10001-01-01 10:00:00Z' AS TIMESTAMPTZ)", "10001-01-01 10:00:00+00:00")]
    [Arguments("to_timestamp('1.5'::DECIMAL(38,30))", "1970-01-01 00:00:01.5+00:00")]
    [Arguments("make_time(1, 2, '30.5'::DECIMAL(38,30))", "01:02:30.5")]
    [Arguments("make_date('2024'::DECIMAL(38,30), 1, 1)", "2024-01-01")]
    [Arguments("CAST('12:00:00+02' AS TIME WITH TIME ZONE)", "12:00:00.000000+02:00:00")]
    [Arguments("CAST('2024-01-01 12:00:00+02' AS TIMESTAMP WITH TIME ZONE)", "2024-01-01 10:00:00+00:00")]
    [Arguments("CAST('abc' AS CHAR(2))", "abc")]
    [Arguments("struct_contains({'a': TIMESTAMP '2024-01-01 00:00:00'}, TIMESTAMPTZ '2024-01-01 00:00:00+00')", "false")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FormatsExtendedValues(string expression, string expected) =>
        GroupingAssertions.CheckAsync($"SELECT ({expression})::VARCHAR", [[expected]]);

    /// <summary>Exercises infinity, BC year numbering, ISO extraction and exact nanosecond arithmetic.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public Task ClassifiesAndOrders()
    {
        const string sql = "SELECT isinf(DATE 'infinity'), isfinite(TIMESTAMP '-infinity'), date_part('year', TIMESTAMP 'infinity'), "
            + "DATE '-infinity' < DATE '0002-01-01 BC', DATE '12000-02-29' < DATE 'infinity', "
            + "year(DATE '0001-12-31 BC'), isodow(DATE '10000-01-01'), "
            + "epoch_ns('1969-12-31 23:59:59.999999999'::TIMESTAMP_NS + INTERVAL '1 microsecond')";
        const long nanos = 999;
        const int saturday = 6;
        return GroupingAssertions.CheckAsync(sql, [[true, false, null, true, true, 0, saturday, nanos]]);
    }

    /// <summary>Checks that failed value conversions are nullable without weakening the type binder.</summary>
    /// <param name="expression">Tolerant SQL cast.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("TRY_CAST('12000-02-30' AS DATE)")]
    [Arguments("TRY_CAST('10000000-01-01' AS DATE)")]
    [Arguments("TRY_CAST('1000000-01-01' AS TIMESTAMP)")]
    [Arguments("TRY_CAST('2262-04-11 23:47:16.854775807' AS TIMESTAMP_NS)")]
    [Arguments("TRY_CAST('1677-09-21 00:12:43.145224192' AS TIMESTAMP_NS)")]
    [Arguments("TRY_CAST('2000-01-01 00:00:60' AS TIMESTAMP)")]
    [Arguments("TRY_CAST('2000-01-01 00:00:00+02:00junk' AS TIMESTAMPTZ)")]
    [Arguments("TRY_CAST('2024-01-01 10:00' AS DATE)")]
    [Arguments("TRY_CAST('2024-01-01 10:00:00+02' AS TIMESTAMP)")]
    [Arguments("TRY_CAST('2024-01-01 1:00' AS TIMESTAMP)")]
    [Arguments("TRY_CAST('2024-01-01 10:00:0' AS TIMESTAMP)")]
    [Arguments("TRY_CAST('2024-01-01 10:00x00' AS TIMESTAMP)")]
    [Arguments("TRY_CAST('2024-01-01 1' AS TIMESTAMP)")]
    [Arguments("TRY_CAST('2024-01-01 10-00' AS TIMESTAMP)")]
    [Arguments("TRY_CAST('2024-01-01 10:00:00.' AS TIMESTAMP)")]
    [Arguments("TRY_CAST('2024-01-01 10:00:00.1234567890' AS TIMESTAMP_NS)")]
    [Arguments("TRY_CAST('2024-01-01 10:00:00x5' AS TIMESTAMP)")]
    [Arguments("TRY_CAST('2024-01-01 10:00:00+25:00' AS TIMESTAMPTZ)")]
    [Arguments("TRY_CAST('2024-01-01 10:00:00+05:60' AS TIMESTAMPTZ)")]
    [Arguments("TRY_CAST('2024-01-01 10:00:00+05x30' AS TIMESTAMPTZ)")]
    [Arguments("TRY_CAST('2024-01-01 10:00:00+0' AS TIMESTAMPTZ)")]
    [Arguments("TRY_CAST('2024-01-01 10:00:00+0530x' AS TIMESTAMPTZ)")]
    [Arguments("TRY_CAST('2024-0a-01' AS DATE)")]
    [Arguments("isoyear(TIMESTAMP 'infinity')")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RejectsInvalidValues(string expression) => GroupingAssertions.CheckAsync($"SELECT {expression}", [[null]]);

    /// <summary>Extracts calendar fields from instants and years beyond the CLR calendar.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public Task ExtractsExtendedFields()
    {
        const string sql = "SELECT date_part('decade', TIMESTAMP '12024-05-05 10:00:00'), date_part('century', '2024-05-05 10:00:00'::TIMESTAMP_S), "
            + "date_part('century', TIMESTAMPTZ '2024-05-05 10:00:00+02'), year('3000000000-01-01'::TIMESTAMP_S), year('-3000000000-01-01'::TIMESTAMP_S), "
            + "week(TIMESTAMPTZ '2024-05-05 10:00:00+00'), isoyear(TIMESTAMPTZ '2024-05-05 10:00:00+00'), "
            + "yearweek(TIMESTAMPTZ '2024-05-05 10:00:00+00'), dayofweek(TIMESTAMPTZ '2024-05-05 10:00:00+00'), "
            + "isodow(TIMESTAMPTZ '1960-05-05 10:00:00+00'), dayofyear(TIMESTAMPTZ '2024-05-05 10:00:00+00'), epoch(TIME '24:00:00'), epoch_us(TIME '24:00:00')";
        const int decade = 1202;
        const int century = 21;
        const long distantYear = 3_000_000_000;
        const int week = 18;
        const int isoYear = 2024;
        const int yearWeek = 202_418;
        const int thursday = 4;
        const int dayOfYear = 126;
        const double daySeconds = 86_400;
        const long dayMicroseconds = 86_400_000_000;
        object?[] expected = [decade, century, century, distantYear, -distantYear, week, isoYear, yearWeek, 0, thursday, dayOfYear, daySeconds, dayMicroseconds];
        return GroupingAssertions.CheckAsync(sql, [expected]);
    }

    /// <summary>Groups infinite timestamps by sign.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public Task GroupsInfinities()
    {
        const string sql = "SELECT count(*) AS n FROM (VALUES (TIMESTAMP 'infinity'), (TIMESTAMP 'infinity'), (TIMESTAMP '-infinity')) t(v) GROUP BY v ORDER BY n";
        const long pair = 2;
        return GroupingAssertions.CheckAsync(sql, [[1L], [pair]]);
    }

    /// <summary>Rejects finite epoch counts of infinities, mixed time lines and out-of-range epoch inputs.</summary>
    /// <param name="sql">Invalid query.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT epoch_us(TIMESTAMP 'infinity')")]
    [Arguments("SELECT to_timestamp(1e30)")]
    [Arguments("SELECT to_timestamp('x')")]
    [Arguments("SELECT epoch_ms(18446744073709551615::UBIGINT)")]
    [Arguments("SELECT make_time(1, 2, '60'::DECIMAL(38,30))")]
    [Arguments("SELECT make_time(1, 2, '-1'::DECIMAL(38,30))")]
    [Arguments("SELECT make_date('2024.5'::DECIMAL(38,30), 1, 1)")]
    [Arguments("SELECT make_date('x', 1, 1)")]
    [Arguments("SELECT make_date(2024.5, 1, 1)")]
    [Arguments("SELECT CAST('abc' AS VARCHAR(0))")]
    public async Task RejectsInvalidOperands(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();

    /// <summary>Requires a cast before comparing absolute instants with unzoned timestamps.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsMixedTimelineComparison() =>
        await Assert.That(static async () => await new Database().Current.QuerySql(
            "SELECT TIMESTAMPTZ '2024-01-01 00:00:00+00' < TIMESTAMP '2024-01-01 00:00:00'",
            CancellationToken.None).SingleAsync()).Throws<InvalidOperationException>();

    /// <summary>Reports millisecond epoch overload result types from integral and temporal declarations.</summary>
    /// <param name="argument">Typed epoch_ms argument.</param>
    /// <param name="expected">Result declaration.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("1::TINYINT", "TIMESTAMP_MS")]
    [Arguments("1::HUGEINT", "TIMESTAMP_MS")]
    [Arguments("1::UBIGINT", "TIMESTAMP_MS")]
    [Arguments("DATE '2024-01-01'", "BIGINT")]
    [Arguments("TIME '01:00:00'", "BIGINT")]
    [Arguments("INTERVAL '1 day'", "BIGINT")]
    [Arguments("TIMESTAMP '2024-01-01 00:00:00'", "BIGINT")]
    [Arguments("TIMESTAMPTZ '2024-01-01 00:00:00+00'", "BIGINT")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task MillisecondEpochTypes(string argument, string expected) =>
        GroupingAssertions.CheckAsync($"SELECT typeof(epoch_ms({argument}))", [[expected]]);

    /// <summary>Infers list types for timestamp precisions and rejects mixed precisions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnpivotsTimestampPrecisions()
    {
        const string sql = "SELECT typeof(unpivot_list('2024-01-01'::TIMESTAMP_S, '2024-01-02'::TIMESTAMP_S)), typeof(unpivot_list('2024-01-01'::TIMESTAMP_MS, NULL)), "
            + "typeof(unpivot_list('2024-01-01'::TIMESTAMP_NS)), unpivot_list(TIMESTAMPTZ '10001-01-01 00:00:00+00')[1]::VARCHAR";
        await GroupingAssertions.CheckAsync(sql, [["TIMESTAMP_S[]", "TIMESTAMP_MS[]", "TIMESTAMP_NS[]", "10001-01-01 00:00:00+00:00"]]);
        await Assert.That(static async () => await new Database().Current.QuerySql(
            "SELECT unpivot_list('2024-01-01'::TIMESTAMP_S, '2024-01-01'::TIMESTAMP_MS)",
            CancellationToken.None).SingleAsync()).Throws<FormatException>();
    }

    /// <summary>Validates type and value recovery before and after checkpoint consolidation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SurvivesJournalAndCheckpoint()
    {
        var directory = Directory.CreateDirectory($"extended-temporal-{Guid.NewGuid():N}");
        var path = Path.Combine(directory.FullName, "values.dbrx");
        var token = CancellationToken.None;
        try
        {
            await using (var original = await DatabaseFile.OpenAsync(path, new(), token))
            {
                _ = await original.ExecuteSqlAsync("CREATE TABLE moments (d DATE, s TIMESTAMP_S, ms TIMESTAMP_MS, ns TIMESTAMP_NS, us TIMESTAMP, z TIMESTAMPTZ, i INTERVAL)", token);
                _ = await original.ExecuteSqlAsync(
                    "INSERT INTO moments VALUES (DATE '0001-01-01 BC', 'infinity', '10000-01-01 00:00:00.001', "
                    + "'1969-12-31 23:59:59.999999999', '12000-01-01 00:00:00.123456', '-infinity', '-2 months 3 days -4 microseconds')", token);
                _ = await original.ExecuteSqlAsync("CREATE TABLE inferred AS SELECT make_timestamp_ns(3) AS stamp", token);
                _ = await original.ExecuteSqlAsync("CREATE TABLE edge AS SELECT make_timestamp_ms(9223372036854775806) AS stamp", token);
            }

            await using (var recovered = await DatabaseFile.OpenAsync(path, new(), token))
            {
                await CheckAsync(recovered);
                await recovered.CheckpointAsync(token);
            }

            await using var checkpoint = await DatabaseFile.OpenAsync(path, new(), token);
            await CheckAsync(checkpoint);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Checks persisted values, including a timestamp whose CLR year cannot be represented.</summary>
    /// <param name="database">Reopened database.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckAsync(DatabaseFile database)
    {
        const string sql = "SELECT d::VARCHAR AS d, isinf(s) AS s, ms::VARCHAR AS ms, epoch_ns(ns) AS ns, us::VARCHAR AS us, "
            + "z::VARCHAR AS z, i FROM moments";
        const int months = -2;
        const int days = 3;
        const long micros = -4;
        var row = await database.Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["d"]).IsEqualTo("0001-01-01 BC");
        await Assert.That((bool)row["s"]!).IsTrue();
        await Assert.That(row["ms"]).IsEqualTo("10000-01-01 00:00:00.001");
        await Assert.That(row["ns"]).IsEqualTo(-1L);
        await Assert.That(row["us"]).IsEqualTo("12000-01-01 00:00:00.123456");
        await Assert.That(row["z"]).IsEqualTo("-infinity");
        var interval = (Interval)row["i"]!;
        await Assert.That(interval.Months).IsEqualTo(months);
        await Assert.That(interval.Days).IsEqualTo(days);
        await Assert.That(interval.Microseconds).IsEqualTo(micros);
        var descriptor = await database.Current.QuerySql("DESCRIBE inferred", CancellationToken.None).SingleAsync();
        await Assert.That(descriptor["column_type"]).IsEqualTo("TIMESTAMP_NS");
        var edge = await database.Current.QuerySql("SELECT epoch_ms(stamp) AS ms FROM edge", CancellationToken.None).SingleAsync();
        await Assert.That(edge["ms"]).IsEqualTo(long.MaxValue - 1);
    }
}
