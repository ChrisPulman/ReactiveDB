// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks SQL date fields that return fractional values.</summary>
public sealed class JulianEpochTests
{
    /// <summary>Checks known day numbers, including times on either side of the Unix epoch.</summary>
    /// <param name="input">Temporal expression.</param>
    /// <param name="expected">Julian day.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("DATE '0001-01-01'", 1_721_426D)]
    [Arguments("DATE '1970-01-01'", 2_440_588D)]
    [Arguments("TIMESTAMP '1969-12-31 18:00:00'", 2_440_587.75)]
    [Arguments("TIMESTAMP '2000-01-01 12:00:00'", 2_451_545.5)]
    [Arguments("DATE '9999-12-31'", 5_373_484D)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Days(string input, double expected) =>
        GroupingAssertions.CheckAsync($"SELECT julian({input}), extract(jd FROM {input}), date_part('Julian',{input})", [[expected, expected, expected]]);

    /// <summary>Checks epoch precision across SQL inputs and ordered struct fields.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Seconds()
    {
        const double half = 0.5;
        const double noon = 43_200;
        const double firstNoon = 2_440_588.5;
        const string fields = "SELECT extract(epoch FROM DATE '1970-01-01'), date_part('EPOCH',TIMESTAMP '1969-12-31 23:59:59.5'), datepart('epoch',TIME '00:00:00.5')";
        await GroupingAssertions.CheckAsync(fields, [[0D, -half, half]]);
        await GroupingAssertions.CheckAsync("SELECT p.* FROM (SELECT date_part(['jd','epoch'],TIMESTAMP '1970-01-01 12:00:00') AS p) t", [[firstNoon, noon]]);
        await GroupingAssertions.CheckAsync("SELECT julian(NULL), date_part('epoch',NULL)", [[null, null]]);
    }

    /// <summary>Checks day and second boundaries.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Truncation()
    {
        const string query = "SELECT date_trunc('jd', TIMESTAMP '1970-01-01 23:59:59.999999'), date_trunc('epoch', TIME '12:00:00.5')";
        const int twelve = 12;
        await GroupingAssertions.CheckAsync(query, [[DateTime.SpecifyKind(DateTime.UnixEpoch, DateTimeKind.Unspecified), new TimeOnly(twelve, 0)]]);
    }

    /// <summary>Rejects operands without a calendar day.</summary>
    /// <param name="sql">Invalid statement.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("SELECT julian(TIME '12:00:00')")]
    [Arguments("SELECT extract(julian FROM INTERVAL '1 day')")]
    [Arguments("SELECT julian(1)")]
    [Arguments("SELECT julian()")]
    [Arguments("SELECT extract(epoch FROM 1)")]
    public async Task Invalid(string sql) =>
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();
}
