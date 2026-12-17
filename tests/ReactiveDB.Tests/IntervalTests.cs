// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks interval parsing, comparison and canonical text.</summary>
public sealed class IntervalTests
{
    /// <summary>Checks calendar components and normalized equality.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Components()
    {
        const int months = 12;
        const int days = 7;
        const long micros = 3_600_000_000;
        const string components = "SELECT CAST('1 year 1 week 1 hour' AS INTERVAL), INTERVAL '30 days' = INTERVAL '1 month', "
            + "CAST(INTERVAL '-1 month 2 days -3 microseconds' AS VARCHAR)";
        await GroupingAssertions.CheckAsync(components, [[new Interval(months, days, micros), true, "-1 months 2 days -3 microseconds"]]);
        const string clocks = "SELECT INTERVAL '00:01:00', INTERVAL '-00:00:01', INTERVAL '+00:00:01', INTERVAL '1 minute 1 second 1 millisecond'";
        await GroupingAssertions.CheckAsync(clocks, [[
            new Interval(0, 0, TimeSpan.MicrosecondsPerMinute),
            new Interval(0, 0, -TimeSpan.MicrosecondsPerSecond),
            new Interval(0, 0, TimeSpan.MicrosecondsPerSecond),
            new Interval(0, 0, TimeSpan.MicrosecondsPerMinute + TimeSpan.MicrosecondsPerSecond + TimeSpan.MicrosecondsPerMillisecond),
        ]]);
        const int halfMonth = 15;
        const int halves = 2;
        await GroupingAssertions.CheckAsync("SELECT INTERVAL '1.5 months', INTERVAL '1.5 days'", [[new Interval(1, halfMonth, 0), new Interval(0, 1, TimeSpan.MicrosecondsPerDay / halves)]]);
        await GroupingAssertions.CheckAsync("SELECT CAST(INTERVAL '1 day' AS INTERVAL)", [[new Interval(0, 1, 0)]]);
        var metadata = await new Database().Current.QuerySql("DESCRIBE SELECT CAST(NULL AS INTERVAL) AS v", CancellationToken.None).SingleAsync();
        await Assert.That(metadata["column_type"]).IsEqualTo("INTERVAL");
        var value = new Interval(1, 0, 0);
        const int thirty = 30;
        await Assert.That(value.Equals(new(0, thirty, 0))).IsTrue();
        await Assert.That(value.GetHashCode()).IsEqualTo(new Interval(0, thirty, 0).GetHashCode());
        await Assert.That(((IComparable)value).CompareTo(null)).IsEqualTo(1);
        await Assert.That(((IComparable)value).CompareTo(value)).IsEqualTo(0);
        await Assert.That(() => ((IComparable)value).CompareTo("invalid")).Throws<ArgumentException>();
        await GroupingAssertions.CheckAsync($"SELECT CAST('{value}' AS INTERVAL)", [[value]]);
    }

    /// <summary>Rejects malformed and overflowing input.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        foreach (var text in new[]
        {
            string.Empty, "1", "bad days", "1 unknown", "00:00", "1 monthss",
            "--01:00:00", "1:1.5:00", "1.5:00:00", "1:-1:00",
            "00:60:00", "00:00:60", "999999999999999999999999999999999 years",
        })
        {
            await GroupingAssertions.CheckAsync($"SELECT TRY_CAST('{text}' AS INTERVAL)", [[null]]);
        }

        await GroupingAssertions.CheckAsync("SELECT TRY_CAST(1 AS INTERVAL), CAST(NULL AS INTERVAL)", [[null, null]]);
        await Assert.That(static async () => await new Database().Current.QuerySql("SELECT CAST('bad' AS INTERVAL)", CancellationToken.None).SingleAsync()).Throws<FormatException>();
    }
}
