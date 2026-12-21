// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks timezone-aware SQL timestamp parsing.</summary>
public sealed class ParseDateZoneTests
{
    /// <summary>Parsed calendar year.</summary>
    private const int Year = 2024;

    /// <summary>Year before the parsed calendar year.</summary>
    private const int PreviousYear = 2023;

    /// <summary>Last month of the year.</summary>
    private const int December = 12;

    /// <summary>Last day of December.</summary>
    private const int LastDay = 31;

    /// <summary>Last hour of the day.</summary>
    private const int LastHour = 23;

    /// <summary>Canonical aware timestamp type.</summary>
    private const string AwareType = "TIMESTAMP WITH TIME ZONE";

    /// <summary>Normalizes numeric and named zones to UTC instants.</summary>
    /// <param name="text">Source timestamp.</param>
    /// <param name="format">SQL layout.</param>
    /// <param name="expected">UTC timestamp.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("2024-01-02 03:04 +02", "%Y-%m-%d %H:%M %z", "2024-01-02T01:04:00Z")]
    [Arguments("2024-01-02 03:04 -0230", "%Y-%m-%d %H:%M %z", "2024-01-02T05:34:00Z")]
    [Arguments("2024-01-02 03:04 +02:30", "%Y-%m-%d %H:%M %z", "2024-01-02T00:34:00Z")]
    [Arguments("2024-01-02 03:04 +00", "%Y-%m-%d %H:%M %z", "2024-01-02T03:04:00Z")]
    [Arguments("2024-01-02 UTC", "%Y-%m-%d %Z", "2024-01-02T00:00:00Z")]
    [Arguments("2024-01-02 GMT", "%Y-%m-%d %Z", "2024-01-02T00:00:00Z")]
    [Arguments("2024-01-02 PST", "%Y-%m-%d %Z", "2024-01-02T08:00:00Z")]
    [Arguments("2024-01-02 EST", "%Y-%m-%d %Z", "2024-01-02T05:00:00Z")]
    [Arguments("2024-01-02 CST", "%Y-%m-%d %Z", "2024-01-02T06:00:00Z")]
    [Arguments("2024-01-02 MST", "%Y-%m-%d %Z", "2024-01-02T07:00:00Z")]
    [Arguments("2024-07-02 PDT", "%Y-%m-%d %Z", "2024-07-02T07:00:00Z")]
    [Arguments("2024-07-02 EDT", "%Y-%m-%d %Z", "2024-07-02T04:00:00Z")]
    [Arguments("2024-07-02 CDT", "%Y-%m-%d %Z", "2024-07-02T05:00:00Z")]
    [Arguments("2024-07-02 MDT", "%Y-%m-%d %Z", "2024-07-02T06:00:00Z")]
    [Arguments("2024-01-02 Z", "%Y-%m-%d %Z", "2024-01-02T00:00:00Z")]
    [Arguments("2024-07-02 America/New_York", "%Y-%m-%d %Z", "2024-07-02T04:00:00Z")]
    [Arguments("+01 2024-060", "%z %Y-%j", "2024-02-28T23:00:00Z")]
    [Arguments("12:00 +01", "%H:%M %z", "1900-01-01T11:00:00Z")]
    [Arguments("UTC-2024", "%Z-%Y", "2024-01-01T00:00:00Z")]
    [Arguments("+012024", "%z%Y", "2023-12-31T23:00:00Z")]
    [Arguments("2024-01-02T03:04:05+0230", "%Y-%m-%dT%H:%M:%S%z", "2024-01-02T00:34:05Z")]
    [Arguments("20240102T030405-02:30", "%Y%m%dT%H%M%S%z", "2024-01-02T05:34:05Z")]
    [Arguments("20240102UTC+02", "%Y%m%dUTC%z", "2024-01-01T22:00:00Z")]
    [Arguments("2024-01-02T03:04:05UTC", "%Y-%m-%dT%H:%M:%S%Z", "2024-01-02T03:04:05Z")]
    [Arguments("2024 % 1 +01", "%Y %% %-H %z", "2024-01-01T00:00:00Z")]
    [Arguments("JanUTC2024", "%b%Z%Y", "2024-01-01T00:00:00Z")]
    [Arguments("UTC12", "%Z%-H", "1900-01-01T12:00:00Z")]
    public async Task Instant(string text, string format, string expected)
    {
        var row = await new Database().Current.QuerySql($"SELECT strptime('{text}','{format}') AS v", CancellationToken.None).SingleAsync();
        await Assert.That(row["v"]).IsEqualTo(DateTimeOffset.Parse(expected, System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>Rejects malformed data without throwing in the tolerant form.</summary>
    /// <param name="text">Invalid timestamp.</param>
    /// <param name="format">SQL layout.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("2024-01-02 +24", "%Y-%m-%d %z")]
    [Arguments("2024-01-02 +01:60", "%Y-%m-%d %z")]
    [Arguments("2024-01-02 UTC", "%Y-%m-%d %z")]
    [Arguments("2024-01-02 Abcd", "%Y-%m-%d %z")]
    [Arguments("2024-01-02 Europe/Unknown", "%Y-%m-%d %Z")]
    [Arguments("2024-03-10 02:30 America/New_York", "%Y-%m-%d %H:%M %Z")]
    [Arguments("2024-01-02 +2", "%Y-%m-%d %z")]
    [Arguments("2024-01-02", "%Y-%m-%d %z")]
    [Arguments("2024-01-02 +01000", "%Y-%m-%d %z")]
    [Arguments("2024-01-02 +01:30", "%Y-%m-%d %z0")]
    [Arguments("2024-02-31 +01", "%Y-%m-%d %z")]
    [Arguments("abc2024 +01", "%Y %z")]
    [Arguments("2024 123UTC", "%Y %Z")]
    [Arguments("2024 UTC+01", "%Y %z")]
    [Arguments("+01nope", "%z%Y")]
    [Arguments("UTC+2024", "%Z-%Y")]
    [Arguments("UTC-2024X", "%Z-%Y")]
    [Arguments("Nope-2024", "%Z-%Y")]
    public async Task Malformed(string text, string format)
    {
        var sql = $"SELECT try_strptime('{text}','{format}') AS v";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["v"]).IsNull();
        var strict = sql.Replace("try_strptime", "strptime", StringComparison.Ordinal);
        await Assert.That(async () => await new Database().Current.QuerySql(strict, CancellationToken.None).SingleAsync()).Throws<FormatException>();
    }

    /// <summary>Retains exact UTC instants when zone normalization crosses the CLR calendar bounds.</summary>
    /// <param name="text">Local timestamp and numeric zone.</param>
    /// <param name="format">SQL timestamp layout.</param>
    /// <param name="microseconds">Expected signed epoch microseconds.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("0001-01-01 +23", "%Y-%m-%d %z", -62_135_679_600_000_000L)]
    [Arguments("9999-12-31 23:59 -23", "%Y-%m-%d %H:%M %z", 253_402_383_540_000_000L)]
    public async Task ExtendedInstant(string text, string format, long microseconds)
    {
        var row = await new Database().Current.QuerySql(
            $"SELECT strptime('{text}','{format}') AS strict_value, try_strptime('{text}','{format}') AS tolerant_value",
            CancellationToken.None).SingleAsync();
        var expected = new SqlExtendedTemporal(microseconds, SqlTemporalUnit.Instant);
        await Assert.That(row["strict_value"]).IsEqualTo(expected);
        await Assert.That(row["tolerant_value"]).IsEqualTo(expected);
    }

    /// <summary>Invalid timezone layouts raise binding or format errors.</summary>
    /// <param name="format">Invalid layout.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("%z%Z")]
    [Arguments("%-z")]
    [Arguments("%-Z")]
    public async Task InvalidLayout(string format) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT try_strptime('UTC','{format}')", CancellationToken.None).SingleAsync()).Throws<FormatException>();

    /// <summary>Retains timezone result declarations without materialized rows.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Metadata()
    {
        var row = await new Database().Current.QuerySql("DESCRIBE SELECT v FROM (SELECT try_strptime(NULL,'%Y %z') AS v WHERE FALSE) t", CancellationToken.None).SingleAsync();
        await Assert.That(row["column_type"]).IsEqualTo(AwareType);
        await GroupingAssertions.CheckAsync("SELECT strptime('2024 %z','%Y %%z')", [[new DateTime(Year, 1, 1, 0, 0, 0, DateTimeKind.Unspecified)]]);
    }

    /// <summary>Promotes mixed format lists to a consistent absolute result type.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Lists()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT strptime('2024-01-02',['%Y-%m-%d','%Y-%m-%d %z']), strptime('2024-01-02 +01',['%Y-%m-%d','%Y-%m-%d %z']), "
            + "try_strptime('bad',['%Y %Z','%Y']), strptime(NULL,'%z'), strptime('UTC',NULL)",
            [[new DateTimeOffset(Year, 1, 2, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(Year, 1, 1, 23, 0, 0, TimeSpan.Zero), null, null, null]]);
        var row = await new Database().Current.QuerySql("DESCRIBE SELECT try_strptime(NULL,['%Y','%Y %Z']) AS v WHERE FALSE", CancellationToken.None).SingleAsync();
        await Assert.That(row["column_type"]).IsEqualTo(AwareType);
    }

    /// <summary>Preserves instants across casts, typed storage and inspection.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task TypedValues()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT typeof(strptime(NULL,'%z')), pg_typeof(strptime('2024 +01','%Y %z')), CAST(strptime('2024 +01','%Y %z') AS TIMESTAMP), "
            + "CAST(strptime('2024 +01','%Y %z') AS DATE), CAST(strptime('2024 +01','%Y %z') AS TIME), CAST(strptime('2024 +01','%Y %z') AS VARCHAR)",
            [[AwareType, "timestamp with time zone", new DateTime(PreviousYear, December, LastDay, LastHour, 0, 0, DateTimeKind.Utc),
                new DateOnly(PreviousYear, December, LastDay), new TimeOnly(LastHour, 0), "2023-12-31 23:00:00+00:00"]]);
        var midnight = new DateTimeOffset(Year, 1, 1, 0, 0, 0, TimeSpan.Zero);
        await GroupingAssertions.CheckAsync(
            "SELECT TIMESTAMPTZ '2024-01-01T01:00:00+01:00', CAST(TIMESTAMP '2024-01-01' AS TIMESTAMPTZ), CAST(DATE '2024-01-01' AS TIMESTAMPTZ), "
            + "CAST(strptime('2024 +00','%Y %z') AS TIMESTAMPTZ), TRY_CAST('bad' AS TIMESTAMPTZ), TRY_CAST(1 AS TIMESTAMPTZ)",
            [[midnight, midnight, midnight, midnight, null, null]]);
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE instants (v TIMESTAMPTZ)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO instants SELECT strptime('2024 +01','%Y %z')", CancellationToken.None);
        var row = await db.Current.QuerySql("SELECT v, typeof(v) AS t FROM instants", CancellationToken.None).SingleAsync();
        await Assert.That(row["v"]).IsEqualTo(new DateTimeOffset(PreviousYear, December, LastDay, LastHour, 0, 0, TimeSpan.Zero));
        await Assert.That(row["t"]).IsEqualTo(AwareType);
    }

    /// <summary>Rejects oversized zone tokens before allocating normalized timestamp text.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task LongMalformedZone()
    {
        const int length = 65_536;
        var token = new string('A', length);
        var query = new Database().Current.QuerySql($"SELECT try_strptime('2024 {token}','%Y %Z') AS v", CancellationToken.None);
        var row = await query.SingleAsync();
        await Assert.That(row["v"]).IsNull();
    }
}
