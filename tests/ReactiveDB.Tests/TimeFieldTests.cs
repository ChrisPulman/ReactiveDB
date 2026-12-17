// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks clock extraction and subsecond precision.</summary>
public sealed class TimeFieldTests
{
    /// <summary>Checks elapsed fields and truncation of clock inputs.</summary>
    /// <param name="unit">Field.</param>
    /// <param name="expected">Extracted value.</param>
    /// <param name="clock">Truncated clock.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("hour", 12, "12:00:00")]
    [Arguments("minute", 34, "12:34:00")]
    [Arguments("second", 56, "12:34:56")]
    [Arguments("millisecond", 56_123, "12:34:56.123")]
    [Arguments("microsecond", 56_123_456, "12:34:56.123456")]
    [Arguments("ms", 56_123, "12:34:56.123")]
    [Arguments("us", 56_123_456, "12:34:56.123456")]
    public async Task Clock(string unit, int expected, string clock)
    {
        var row = await new Database().Current.QuerySql(
            $"SELECT date_part('{unit}',TIME '12:34:56.123456') AS p, date_trunc('{unit}',TIME '12:34:56.123456') AS t",
            CancellationToken.None).SingleAsync();
        await Assert.That(row["p"]).IsEqualTo(expected);
        await Assert.That(row["t"]).IsEqualTo(TimeOnly.Parse(clock, System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>Checks timestamp subseconds, date midnight and direct extractors.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Calendar()
    {
        const int millis = 56_123;
        const int micros = 56_123_456;
        var stamp = DateTime.Parse("2024-01-01 12:34:56.123", System.Globalization.CultureInfo.InvariantCulture);
        var day = DateOnly.Parse("2024-01-01", System.Globalization.CultureInfo.InvariantCulture);
        await GroupingAssertions.CheckAsync(
            "SELECT millisecond(TIMESTAMP '2024-01-01 12:34:56.123456'), microsecond(TIME '12:34:56.123456'), "
            + "date_part('milliseconds',DATE '2024-01-01'), date_part('microseconds',DATE '2024-01-01'), "
            + "date_trunc('millisecond',TIMESTAMP '2024-01-01 12:34:56.123456'), date_trunc('microsecond',DATE '2024-01-01')",
            [[millis, micros, 0, 0, stamp, day]]);
        var row = await new Database().Current.QuerySql(
            "SELECT date_trunc('microseconds',TIMESTAMP '2024-01-01 12:34:56.123456') AS t",
            CancellationToken.None).SingleAsync();
        await Assert.That(row["t"]).IsEqualTo(DateTime.Parse("2024-01-01 12:34:56.123456", System.Globalization.CultureInfo.InvariantCulture));
    }

    /// <summary>Rejects calendar-only and unknown fields on clocks.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        foreach (var unit in new[] { "year", "unknown" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(
                $"SELECT date_part('{unit}',TIME '12:00:00')",
                CancellationToken.None).SingleAsync()).Throws<FormatException>();
        }
    }
}
