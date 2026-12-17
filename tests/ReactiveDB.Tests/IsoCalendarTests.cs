// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks ISO week boundaries and Gregorian ordinals.</summary>
public sealed class IsoCalendarTests
{
    /// <summary>Extracts week-year boundaries through all entry points.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Extract()
    {
        const int year = 2020;
        const int week = 53;
        const int yearWeek = 202_053;
        const int friday = 5;
        const int sunday = 7;
        await GroupingAssertions.CheckAsync(
            "SELECT week(DATE '2021-01-01'), isoyear(DATE '2021-01-01'), yearweek(DATE '2021-01-01'), "
            + "dow(DATE '2021-01-01'), isodow(DATE '2021-01-03'), doy(DATE '2021-01-01')",
            [[week, year, yearWeek, friday, sunday, 1]]);
        foreach (var name in new[] { "w", "week", "weeks", "weekofyear", "isoyear", "yearweek", "dow", "dayofweek", "weekday", "isodow", "doy", "dayofyear" })
        {
            var row = await new Database().Current.QuerySql($"SELECT date_part('{name}',DATE '2021-01-03') AS a, extract({name} FROM DATE '2021-01-03') AS b", CancellationToken.None).SingleAsync();
            await Assert.That(row["a"]).IsEqualTo(row["b"]);
        }

        await GroupingAssertions.CheckAsync("SELECT dow(DATE '2021-01-03'), isodow(DATE '2021-01-04'), week(NULL)", [[0, 1, null]]);
    }

    /// <summary>Truncates at Monday boundaries and preserves temporal representation.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Truncation()
    {
        const string truncation = "SELECT date_trunc('week',DATE '2021-01-01'), date_trunc('isoyear',TIMESTAMP '2021-01-01 12:00:00')";
        var monday = DateOnly.Parse("2020-12-28", System.Globalization.CultureInfo.InvariantCulture);
        var isoStart = DateOnly.Parse("2019-12-30", System.Globalization.CultureInfo.InvariantCulture).ToDateTime(TimeOnly.MinValue);
        await GroupingAssertions.CheckAsync(truncation, [[monday, isoStart]]);
        foreach (var name in new[] { "w", "week", "weeks", "weekofyear", "yearweek" })
        {
            await GroupingAssertions.CheckAsync($"SELECT date_trunc('{name}',DATE '2021-01-01')", [[monday]]);
        }

        const int gregorianYear = 2021;
        foreach (var name in new[] { "dow", "isodow", "doy", "dayofweek", "dayofyear" })
        {
            await GroupingAssertions.CheckAsync($"SELECT date_trunc('{name}',DATE '2021-01-01')", [[new DateOnly(gregorianYear, 1, 1)]]);
        }

        const int lastWeek = 53;
        await GroupingAssertions.CheckAsync("SELECT p.* FROM (SELECT date_part(['week','dow'],DATE '2021-01-03') AS p) t", [[lastWeek, 0]]);
        foreach (var sql in new[] { "SELECT week()", "SELECT week(1)" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();
        }
    }
}
