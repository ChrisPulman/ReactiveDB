// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Embedded IANA catalog display states and SQL integration.</summary>
public sealed class TimezoneNamesTests
{
    /// <summary>Checks fixed-date states across hemispheres and unusual offsets.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task States()
    {
        const string newYork = "America/New_York";
        const int irishSummer = 3_600;
        const int nepal = 20_700;
        const int howeWinter = 37_800;
        const int howeSummer = 39_600;
        const int easternStandard = -18_000;
        const int easternDaylight = -14_400;
        const int localMean = -17_762;
        const int modernYear = 2026;
        const int recurringYear = 2500;
        foreach (var year in new[] { modernYear, recurringYear })
        {
            var winter = Rows(new(year, 1, 15, 0, 0, 0, DateTimeKind.Utc));
            var summer = Rows(new(year, 7, 15, 0, 0, 0, DateTimeKind.Utc));
            await Check(winter, newYork, "EST", easternStandard, false);
            await Check(summer, newYork, "EDT", easternDaylight, true);
            await Check(winter, "Europe/Dublin", "GMT", 0, true);
            await Check(summer, "Europe/Dublin", "IST", irishSummer, false);
            await Check(winter, "Australia/Lord_Howe", "+11", howeSummer, true);
            await Check(summer, "Australia/Lord_Howe", "+1030", howeWinter, false);
            await Check(winter, "Asia/Kathmandu", "+0545", nepal, false);
            await Check(winter, "UTC", "UTC", 0, false);
            await Check(winter, "US/Eastern", "EST", easternStandard, false);
        }

        var ancient = Rows(new(1800, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        await Check(ancient, newYork, "LMT", localMean, false);
        await Check(Rows(new(1900, 1, 1, 0, 0, 0, DateTimeKind.Utc)), newYork, "EST", easternStandard, false);
        var historical = Rows(new(2000, 4, 2, 7, 0, 0, DateTimeKind.Utc));
        await Check(historical, newYork, "EDT", easternDaylight, true);
        var exact = Rows(new(modernYear, 3, 8, 7, 0, 0, DateTimeKind.Utc));
        await Check(exact, newYork, "EDT", easternDaylight, true);
    }

    /// <summary>Checks source spellings, ordinary relational operators and quoted strings.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Sql()
    {
        foreach (var source in new[] { "pg_timezone_names()", "PG_TIMEZONE_NAMES ( )", "pg_catalog.pg_timezone_names", "pg_timezone_names" })
        {
            var row = await new Database().Current.QuerySql($"SELECT * FROM {source} WHERE name = 'UTC'", CancellationToken.None).SingleAsync();
            await Assert.That(string.Join(',', row.Keys)).IsEqualTo("name,abbrev,utc_offset,is_dst");
            await Assert.That(row["abbrev"]).IsEqualTo("UTC");
            await Assert.That(row["utc_offset"]).IsEqualTo(new Interval(0, 0, 0));
            await Assert.That((bool)row["is_dst"]!).IsFalse();
        }

        const string joinSql = "SELECT a.name FROM pg_timezone_names() a JOIN pg_timezone_names() b ON a.name = b.name WHERE a.name = 'UTC'";
        var joined = await new Database().Current.QuerySql(joinSql, CancellationToken.None).SingleAsync();
        await Assert.That(joined["name"]).IsEqualTo("UTC");
        var literal = await new Database().Current.QuerySql("SELECT 'FROM pg_timezone_names()' AS text", CancellationToken.None).SingleAsync();
        await Assert.That(literal["text"]).IsEqualTo("FROM pg_timezone_names()");
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE timezone_probe (id INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO timezone_probe VALUES (1)", CancellationToken.None);
        var physical = await database.Current.QuerySql("SELECT 'FROM pg_timezone_names()' AS text FROM timezone_probe", CancellationToken.None).SingleAsync();
        await Assert.That(physical["text"]).IsEqualTo("FROM pg_timezone_names()");
        const int minimumZones = 500;
        var count = await new Database().Current.QuerySql("SELECT COUNT(*) AS n FROM pg_timezone_names()", CancellationToken.None).SingleAsync();
        await Assert.That((long)count["n"]!).IsGreaterThan(minimumZones);
    }

    /// <summary>Rejects arguments and honors cancelled enumeration.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Errors()
    {
        await Assert.That(static async () => await new Database().Current.QuerySql("SELECT * FROM pg_timezone_names(1)", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(async () => await new Database().Current.QuerySql("SELECT * FROM pg_timezone_names()", cancellation.Token).ToArrayAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>Reads the catalog at an explicit UTC instant.</summary>
    /// <param name="instant">UTC time.</param>
    /// <returns>Rows indexed by zone identifier.</returns>
    private static Dictionary<string, object?[]> Rows(DateTime instant)
    {
        var rows = new Dictionary<string, object?[]>(StringComparer.Ordinal);
        foreach (var row in SqlZoneRules.Names(SqlExtendedTemporal.EpochNanoseconds(instant)))
        {
            rows.Add((string)row[0]!, row);
        }

        return rows;
    }

    /// <summary>Checks one display state.</summary>
    /// <param name="rows">Catalog rows.</param>
    /// <param name="name">Zone identifier.</param>
    /// <param name="abbreviation">Expected abbreviation.</param>
    /// <param name="seconds">Expected offset.</param>
    /// <param name="daylight">Expected saving flag.</param>
    /// <returns>Completion.</returns>
    private static async Task Check(Dictionary<string, object?[]> rows, string name, string abbreviation, int seconds, bool daylight)
    {
        const long microsPerSecond = 1_000_000L;
        var row = rows[name];
        await Assert.That(row[1]).IsEqualTo(abbreviation);
        await Assert.That(row[2]).IsEqualTo(new Interval(0, 0, seconds * microsPerSecond));
        await Assert.That(row[3]).IsEqualTo(daylight);
    }
}
