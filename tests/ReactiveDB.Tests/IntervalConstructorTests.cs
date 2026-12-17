// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks interval constructors and component boundaries.</summary>
public sealed class IntervalConstructorTests
{
    /// <summary>Constructs each supported unit.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Units()
    {
        var names = new[] { "millennia", "centuries", "decades", "years", "quarters", "months", "weeks", "days", "hours", "minutes", "seconds", "milliseconds", "microseconds" };
        var expected = new[]
        {
            "12000 months 0 days 0 microseconds", "1200 months 0 days 0 microseconds", "120 months 0 days 0 microseconds",
            "12 months 0 days 0 microseconds", "3 months 0 days 0 microseconds", "1 months 0 days 0 microseconds",
            "0 months 7 days 0 microseconds", "0 months 1 days 0 microseconds", "0 months 0 days 3600000000 microseconds",
            "0 months 0 days 60000000 microseconds", "0 months 0 days 1000000 microseconds",
            "0 months 0 days 1000 microseconds", "0 months 0 days 1 microseconds",
        };
        for (var i = 0; i < names.Length; i++)
        {
            await GroupingAssertions.CheckAsync($"SELECT CAST(to_{names[i]}(1) AS VARCHAR), to_{names[i]}(NULL)", [[expected[i], null]]);
        }

        await GroupingAssertions.CheckAsync("SELECT to_seconds(CAST(2 AS HUGEINT))", [[new Interval(0, 0, TimeSpan.MicrosecondsPerSecond + TimeSpan.MicrosecondsPerSecond)]]);
        const int two = 2;
        await GroupingAssertions.CheckAsync("SELECT to_seconds(0.0000005), to_milliseconds(-0.0005), to_days(1.5)", [[new Interval(0, 0, 1), new Interval(0, 0, -1), new Interval(0, two, 0)]]);
    }

    /// <summary>Rejects invalid arity and overflowing results.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        foreach (var sql in new[]
        {
            "SELECT to_days()", "SELECT to_months(1,2)", "SELECT to_days('bad')",
            "SELECT to_years(2147483647)", "SELECT to_hours(9223372036854775807)",
            "SELECT to_seconds(1e300)",
        })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();
        }
    }
}
