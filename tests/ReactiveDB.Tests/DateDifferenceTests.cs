// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks temporal boundary and complete-unit differences.</summary>
public sealed class DateDifferenceTests
{
    /// <summary>Single source row for bound temporal expressions.</summary>
    private static readonly int[] Input = [0];

    /// <summary>Checks calendar boundaries and complete months in both directions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Calendar()
    {
        const long two = 2;
        const long four = 4;
        const string sql = "SELECT date_diff('month',DATE '1992-09-15',DATE '1992-11-14'), "
            + "date_sub('month',DATE '1992-09-15',DATE '1992-11-14'), "
            + "datesub('month',DATE '1992-11-14',DATE '1992-09-15'), "
            + "datediff('quarter',DATE '2023-12-31',DATE '2024-04-01'), "
            + "date_sub('month',DATE '2024-01-31',DATE '2024-02-29'), "
            + "date_sub('year',DATE '2020-02-29',DATE '2024-02-29'), "
            + "date_diff('year',DATE '2023-12-31',DATE '2024-01-01'), "
            + "date_sub('quarter',DATE '2024-01-01',DATE '2024-04-01')";
        await GroupingAssertions.CheckAsync(sql, [[two, 1L, -1L, two, 1L, four, 1L, 1L]]);
    }

    /// <summary>Checks large calendar units and abbreviated parts.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LargeUnits()
    {
        const string sql = "SELECT date_diff('dec',DATE '1999-12-31',DATE '2000-01-01'), "
            + "date_diff('cent',DATE '1999-12-31',DATE '2000-01-01'), "
            + "date_diff('mil',DATE '1999-12-31',DATE '2000-01-01'), "
            + "date_sub('decs',DATE '1990-01-01',DATE '2000-01-01'), "
            + "date_sub('centuries',DATE '1900-01-01',DATE '2000-01-01'), "
            + "date_sub('millennia',DATE '1000-01-01',DATE '2000-01-01'), "
            + "date_diff('yr',DATE '2023-12-31',DATE '2024-01-01'), "
            + "date_diff('mon',DATE '2024-01-31',DATE '2024-02-01')";
        await GroupingAssertions.CheckAsync(sql, [[1L, 1L, 1L, 1L, 1L, 1L, 1L, 1L]]);
    }

    /// <summary>Distinguishes ISO week-year crossings from whole elapsed years.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IsoYears()
    {
        const string sql = "SELECT datediff('isoyear', DATE '2020-12-31', DATE '2021-01-01'), "
            + "date_diff('isoyear', DATE '2021-01-03', DATE '2021-01-04'), "
            + "date_sub('isoyear', DATE '2021-01-03', DATE '2021-01-04'), "
            + "date_diff('yearweek', DATE '2021-01-03', DATE '2021-01-10'), "
            + "date_sub('weekofyear', DATE '2021-01-10', DATE '2021-01-03'), "
            + "date_diff('jd', DATE '2021-01-03', DATE '2021-01-04')";
        await GroupingAssertions.CheckAsync(sql, [[0L, 1L, 0L, 1L, -1L, 1L]]);
    }

    /// <summary>Truncates input timestamps to microsecond precision.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Submicroseconds()
    {
        const int nine = 9;
        var origin = new DateTime(2024, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var columns = new Dictionary<string, Func<int, object?>> { ["a"] = _ => origin.AddTicks(nine), ["b"] = _ => origin.AddTicks(TimeSpan.TicksPerMicrosecond) };
        var row = await Input.ToAsyncEnumerable().QuerySql("SELECT date_sub('us',a,b) AS s, date_diff('us',a,b) AS d FROM inputs", columns).SingleAsync();
        await Assert.That(row["s"]).IsEqualTo(1L);
        await Assert.That(row["d"]).IsEqualTo(1L);
    }

    /// <summary>Checks elapsed units, boundaries and time-only inputs.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FixedUnits()
    {
        const string sql = "SELECT date_diff('day',TIMESTAMP '2024-01-01 23:59:59',TIMESTAMP '2024-01-02 00:00:00'), "
            + "date_sub('day',TIMESTAMP '2024-01-01 23:59:59',TIMESTAMP '2024-01-02 00:00:00'), "
            + "date_diff('week',DATE '2024-01-07',DATE '2024-01-08'), "
            + "date_diff('week',DATE '2024-01-08',DATE '2024-01-15'), "
            + "date_sub('week',DATE '2024-01-08',DATE '2024-01-15'), "
            + "date_diff('hour',TIME '12:59:59',TIME '13:00:00'), date_sub('hour',TIME '12:59:59',TIME '13:00:00'), "
            + "date_diff('minute',TIME '12:00:00',TIME '12:01:00'), "
            + "date_diff('second',TIME '12:00:00',TIME '12:00:01'), "
            + "date_diff('millisecond',TIME '12:00:00',TIME '12:00:01'), "
            + "date_diff('microsecond',TIME '12:00:00',TIME '12:00:01')";
        const long thousand = 1000;
        const long million = 1_000_000;
        await GroupingAssertions.CheckAsync(sql, [[1L, 0L, 0L, 1L, 1L, 1L, 0L, 1L, 1L, thousand, million]]);
    }

    /// <summary>Checks null handling and invalid values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullAndInvalid()
    {
        await GroupingAssertions.CheckAsync("SELECT date_diff(NULL,1,2), date_diff('day',NULL,1), date_sub('day',1,NULL)", [[null, null, null]]);
        foreach (var sql in new[]
        {
            "SELECT date_diff('unknown',DATE '2024-01-01',DATE '2024-01-02')",
            "SELECT date_diff('day',1,2)",
            "SELECT date_diff('day',TIME '01:00:00',TIME '02:00:00')",
            "SELECT date_diff('hour',TIME '01:00:00',DATE '2024-01-01')",
            "SELECT date_sub('day',DATE '2024-01-01')",
        })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }
}
