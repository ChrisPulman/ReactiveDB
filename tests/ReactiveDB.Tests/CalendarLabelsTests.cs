// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks calendar names and month endpoints.</summary>
public sealed class CalendarLabelsTests
{
    /// <summary>English name of the fourth weekday.</summary>
    private const string Thursday = "Thursday";

    /// <summary>Checks leap years, timestamp inputs and year boundaries.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Calendar()
    {
        const string sql = "SELECT dayname(DATE '2024-02-29'), monthname(TIMESTAMP '2024-02-29 23:59:59'), "
            + "last_day(DATE '2024-02-01'), last_day(TIMESTAMP '2023-02-15 13:00:00'), "
            + "last_day(DATE '9999-12-01'), dayname(NULL), monthname(NULL), last_day(NULL)";
        var leap = DateOnly.ParseExact("2024-02-29", "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        var common = DateOnly.ParseExact("2023-02-28", "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
        await GroupingAssertions.CheckAsync(sql, [[Thursday, "February", leap, common, DateOnly.MaxValue, null, null, null]]);
    }

    /// <summary>Checks all English weekdays and representative month names.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Names()
    {
        const string sql = "SELECT dayname(DATE '2024-01-01'), dayname(DATE '2024-01-02'), dayname(DATE '2024-01-03'), "
            + "dayname(DATE '2024-01-04'), dayname(DATE '2024-01-05'), dayname(DATE '2024-01-06'), dayname(DATE '2024-01-07'), "
            + "monthname(DATE '2024-01-01'), monthname(DATE '2024-12-01')";
        await GroupingAssertions.CheckAsync(sql, [["Monday", "Tuesday", "Wednesday", Thursday, "Friday", "Saturday", "Sunday", "January", "December"]]);
    }

    /// <summary>Returns English names regardless of the calling culture.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvariantNames()
    {
        var original = System.Globalization.CultureInfo.CurrentCulture;
        try
        {
            System.Globalization.CultureInfo.CurrentCulture = System.Globalization.CultureInfo.GetCultureInfo("fr-FR");
            await GroupingAssertions.CheckAsync("SELECT dayname(DATE '2024-02-29'), monthname(DATE '2024-02-29')", [[Thursday, "February"]]);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = original;
        }
    }

    /// <summary>Rejects unsupported types and incorrect arities.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Invalid()
    {
        foreach (var sql in new[] { "SELECT dayname(1)", "SELECT monthname(TIME '12:00:00')", "SELECT last_day('2024-02-01')", "SELECT dayname()", "SELECT monthname(1,2)" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }
}
