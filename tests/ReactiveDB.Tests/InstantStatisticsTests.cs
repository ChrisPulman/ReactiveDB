// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks continuous statistics over absolute timestamp instants.</summary>
public sealed class InstantStatisticsTests
{
    /// <summary>Two instants three hours apart, expressed using different offsets.</summary>
    private const string Input = " FROM (VALUES (TIMESTAMPTZ '2024-01-01 02:00:00+02'), (TIMESTAMPTZ '2024-01-01 04:00:00+01'), (NULL)) t(v)";

    /// <summary>Half the elapsed input range, in microseconds.</summary>
    private const long Deviation = 5_400_000_000;

    /// <summary>Half the elapsed input range, in minutes.</summary>
    private const int HalfMinutes = 90;

    /// <summary>Quarter of the elapsed input range, in minutes.</summary>
    private const int QuarterMinutes = 45;

    /// <summary>Checks interpolation and deviation in UTC rather than local clock fields.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Grouped()
    {
        var middle = new DateTimeOffset(2024, 1, 1, 1, 30, 0, TimeSpan.Zero);
        await GroupingAssertions.CheckAsync(
            $"SELECT median(v), quantile_cont(v,0.5), mad(v){Input}",
            [[middle, middle, new Interval(0, 0, Deviation)]]);
        await GroupingAssertions.CheckAsync(
            $"SELECT median(DISTINCT v), quantile_cont(v,0.5) FILTER (WHERE v IS NOT NULL), mad(DISTINCT v){Input}",
            [[middle, middle, new Interval(0, 0, Deviation)]]);
    }

    /// <summary>Checks list overloads, duplicate fractions and descending ordered percentiles.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ListsAndPercentiles()
    {
        var middle = new DateTimeOffset(2024, 1, 1, 1, 30, 0, TimeSpan.Zero);
        const string list = "[TIMESTAMPTZ '2024-01-01 02:00:00+02', NULL, TIMESTAMPTZ '2024-01-01 04:00:00+01']";
        await GroupingAssertions.CheckAsync(
            $"SELECT list_median({list}), list_aggregate({list},'quantile_cont',0.5), list_mad({list})",
            [[middle, middle, new Interval(0, 0, Deviation)]]);
        await GroupingAssertions.CheckAsync(
            $"SELECT list_extract(q,1), list_extract(q,2), list_extract(q,3), list_extract(q,4) FROM (SELECT quantile_cont(v,[1,0.5,0,0.5]) AS q{Input}) s",
            [[middle.AddMinutes(HalfMinutes), middle, middle.AddMinutes(-HalfMinutes), middle]]);
        await GroupingAssertions.CheckAsync(
            $"SELECT percentile_cont(0.25) WITHIN GROUP (ORDER BY v DESC){Input}",
            [[middle.AddMinutes(QuarterMinutes)]]);
    }

    /// <summary>Checks moving frames, singleton and empty reductions.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WindowsAndEmpty()
    {
        var first = new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var middle = first.AddMinutes(HalfMinutes);
        await GroupingAssertions.CheckAsync(
            "SELECT median(v) OVER (ORDER BY v ROWS BETWEEN 1 PRECEDING AND CURRENT ROW), "
            + "quantile_cont(v,0.5) OVER (ORDER BY v ROWS BETWEEN 1 PRECEDING AND CURRENT ROW), "
            + $"mad(v) OVER (ORDER BY v ROWS BETWEEN 1 PRECEDING AND CURRENT ROW){Input} WHERE v IS NOT NULL ORDER BY v",
            [[first, first, new Interval(0, 0, 0)], [middle, middle, new Interval(0, 0, Deviation)]]);
        await GroupingAssertions.CheckAsync(
            $"SELECT median(v), quantile_cont(v,0.5), mad(v){Input} WHERE FALSE",
            [[null, null, null]]);
    }

    /// <summary>Checks equivalent instants, microsecond inputs and odd sample counts.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PrecisionAndEquivalentOffsets()
    {
        var expected = new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.Zero).AddMicroseconds(1);
        await GroupingAssertions.CheckAsync(
            "SELECT median(v), quantile_cont(v,0.5), mad(v) FROM (VALUES "
            + "(TIMESTAMPTZ '2024-01-01 00:00:00.000001+00'),"
            + "(TIMESTAMPTZ '2024-01-01 02:00:00.000001+02'),"
            + "(TIMESTAMPTZ '2023-12-31 19:00:00.000001-05')) t(v)",
            [[expected, expected, new Interval(0, 0, 0)]]);
    }
}
