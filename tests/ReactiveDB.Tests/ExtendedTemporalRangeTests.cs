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
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RejectsInvalidValues(string expression) => GroupingAssertions.CheckAsync($"SELECT {expression}", [[null]]);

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
