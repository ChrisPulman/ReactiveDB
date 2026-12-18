// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks explicit interval normalization.</summary>
public sealed class NormalizedIntervalTests
{
    /// <summary>Checks signed carries and null propagation.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Carries()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT CAST(normalized_interval(to_months(2147483647) + to_days(30)) AS VARCHAR)",
            [["2147483647 months 30 days 0 microseconds"]]);
        await GroupingAssertions.CheckAsync(
            "SELECT CAST(normalized_interval(INTERVAL '-2147483648 months -2147483648 days -9223372036854775808 microseconds') AS VARCHAR), "
            + "CAST(normalized_interval(INTERVAL '2147483647 months 2147483647 days 9223372036854775807 microseconds') AS VARCHAR)",
            [["-2147483648 months -2147483648 days -9223372036854775808 microseconds",
              "2147483647 months 2147483647 days 9223372036854775807 microseconds"]]);
        await GroupingAssertions.CheckAsync(
            "SELECT CAST(normalized_interval(INTERVAL '-2147483648 months -1 microsecond') AS VARCHAR)",
            [["-2147483648 months -1 days 86399999999 microseconds"]]);
        const int leapYear = 2024;
        const int february = 2;
        const int leapDay = 29;
        await GroupingAssertions.CheckAsync(
            "SELECT CAST(normalized_interval(INTERVAL '30 days') AS VARCHAR), "
            + "CAST(normalized_interval(INTERVAL '-45 days') AS VARCHAR), "
            + "CAST(normalized_interval(INTERVAL '-1 microsecond') AS VARCHAR), normalized_interval(NULL)",
            [["1 months 0 days 0 microseconds", "-2 months 15 days 0 microseconds", "-1 months 29 days 86399999999 microseconds", null]]);
        await GroupingAssertions.CheckAsync("SELECT CAST(normalized_interval(INTERVAL '1 month -1 day 36 hours') AS VARCHAR)", [["1 months 0 days 43200000000 microseconds"]]);
        await GroupingAssertions.CheckAsync("SELECT CAST(DATE '2024-01-31' + normalized_interval(INTERVAL '30 days') AS DATE)", [[new DateOnly(leapYear, february, leapDay)]]);
    }

    /// <summary>Rejects invalid operands and arity.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        foreach (var sql in new[]
        {
            "SELECT normalized_interval()", "SELECT normalized_interval(1,2)", "SELECT normalized_interval(1)",
        })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();
        }
    }
}
