// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Temporal interpolation and calendar rounding.</summary>
public sealed class TemporalBinsTests
{
    /// <summary>Checks calendar and clock units using the first and last bucket.</summary>
    /// <param name="low">Lower bound.</param>
    /// <param name="high">Upper bound.</param>
    /// <param name="count">Requested count.</param>
    /// <param name="first">Expected first timestamp.</param>
    /// <param name="last">Expected last timestamp.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("1992-01-01", "2000-01-01", 2, "1996-01-01", "2000-01-01")]
    [Arguments("1992-01-01 12:23:37", "2000-01-01 04:03:21", 5, "1993-10-01", "2000-02-01")]
    [Arguments("1992-01-01 12:23:37", "1992-12-01 04:03:21", 4, "1992-03-27", "1992-12-02")]
    [Arguments("1992-01-01 12:23:37", "1992-01-31 04:03:21", 4, "1992-01-11", "1992-02-01")]
    [Arguments("1992-01-01 01:23:37.999", "1992-01-01 23:03:21.3", 4, "1992-01-01 07:30:00", "1992-01-02")]
    [Arguments("1992-01-01 01:23:37.999", "1992-01-01 01:53:21.3", 4, "1992-01-01 01:31:30", "1992-01-01 01:54:00")]
    [Arguments("1992-01-01 01:23:01.999", "1992-01-01 01:23:49.377", 4, "1992-01-01 01:23:14", "1992-01-01 01:23:50")]
    [Arguments("1992-01-01 01:23:01.2", "1992-01-01 01:23:01.943", 4, "1992-01-01 01:23:01.38575", "1992-01-01 01:23:01.943")]
    [Arguments("2024-06-21 15:00:00.123456", "2024-06-21 15:00:00.123458", 10, "2024-06-21 15:00:00.123456", "2024-06-21 15:00:00.123458")]
    [Arguments("2024-01-01", "2024-01-05", 2, "2024-01-03", "2024-01-05")]
    [Arguments("2024-01-01", "2024-01-02", 2, "2024-01-01 12:00:00", "2024-01-02")]
    [Arguments("2024-01-01", "2024-01-01 01:00:00", 2, "2024-01-01 00:30:00", "2024-01-01 01:00:00")]
    public Task Calendar(string low, string high, int count, string first, string last)
    {
        var bins = $"equi_width_bins(TIMESTAMP '{low}', TIMESTAMP '{high}', {count}, true)";
        return GroupingAssertions.CheckAsync($"SELECT {bins}[1] = TIMESTAMP '{first}', {bins}[-1] = TIMESTAMP '{last}'", [[true, true]]);
    }

    /// <summary>Checks interpolation, mixed inputs and output domains.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Domains()
    {
        const int leapYear = 2024;
        const int february = 2;
        const int leapDay = 29;
        const int sameYear = 2020;
        await GroupingAssertions.CheckAsync(
            "SELECT equi_width_bins(DATE '2024-02-28',DATE '2024-03-01',2)[1], equi_width_bins(DATE '2024-01-01',TIMESTAMP '2024-01-02',2)[1]",
            [[new DateOnly(leapYear, february, leapDay), new DateTime(2024, 1, 1, 12, 0, 0, DateTimeKind.Unspecified)]]);
        await GroupingAssertions.CheckAsync(
            "SELECT equi_width_bins(make_timestamptz(-2),make_timestamptz(2),2)[1], equi_width_bins(DATE '2020-01-01',DATE '2020-01-01',2,true)[1]",
            [[DateTimeOffset.UnixEpoch, new DateOnly(sameYear, 1, 1)]]);
        await GroupingAssertions.CheckAsync(
            "SELECT equi_width_bins(TIMESTAMP '0001-01-01', TIMESTAMP '0001-01-01 00:00:00.000001',10,true)[1]",
            [[DateTime.MinValue]]);
    }

    /// <summary>Rejects reversed and incompatible bounds.</summary>
    /// <param name="bounds">Invalid pair.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("DATE '2020-01-01',DATE '2019-01-01'")]
    [Arguments("1,DATE '2019-01-01'")]
    [Arguments("DATE '2019-01-01',1")]
    public async Task Invalid(string bounds)
    {
        var sql = $"SELECT equi_width_bins({bounds},2)";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();
    }
}
