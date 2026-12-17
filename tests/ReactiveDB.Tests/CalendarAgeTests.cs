// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks symbolic signed calendar ages.</summary>
public sealed class CalendarAgeTests
{
    /// <summary>Checks borrowing, signs, leap dates and clock components.</summary>
    /// <param name="left">First expression.</param>
    /// <param name="right">Second expression.</param>
    /// <param name="months">Expected months.</param>
    /// <param name="days">Expected days.</param>
    /// <param name="micros">Expected elapsed microseconds.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("DATE '2024-03-01'", "DATE '2024-02-28'", 0, 2, 0L)]
    [Arguments("DATE '2024-02-28'", "DATE '2024-03-01'", 0, -2, 0L)]
    [Arguments("DATE '2024-02-29'", "DATE '2024-01-31'", 0, 29, 0L)]
    [Arguments("DATE '2024-03-31'", "DATE '2024-02-29'", 1, 2, 0L)]
    [Arguments("DATE '2025-02-28'", "DATE '2024-02-29'", 11, 28, 0L)]
    [Arguments("TIMESTAMP '2024-03-01 01:00:00'", "TIMESTAMP '2024-02-29 02:00:00'", 0, 0, 82_800_000_000L)]
    [Arguments("TIMESTAMP '2024-02-29 02:00:00'", "TIMESTAMP '2024-03-01 01:00:00'", 0, 0, -82_800_000_000L)]
    [Arguments("TIMESTAMP '2024-01-01 00:00:00.000003'", "DATE '2024-01-01'", 0, 0, 3L)]
    [Arguments("DATE '2024-01-01'", "DATE '2024-01-01'", 0, 0, 0L)]
    public async Task Calendar(string left, string right, int months, int days, long micros)
    {
        var row = await new Database().Current.QuerySql($"SELECT age({left},{right}) AS a", CancellationToken.None).SingleAsync();
        var age = (Interval)row["a"]!;
        await Assert.That(age.Months).IsEqualTo(months);
        await Assert.That(age.Days).IsEqualTo(days);
        await Assert.That(age.Microseconds).IsEqualTo(micros);
    }

    /// <summary>Checks nulls and invalid operands.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        await GroupingAssertions.CheckAsync("SELECT age(NULL,DATE '2024-01-01'), age(DATE '2024-01-01',NULL)", [[null, null]]);
        foreach (var sql in new[] { "SELECT age(1,2)", "SELECT age(TIME '01:00:00',DATE '2024-01-01')", "SELECT age()" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();
        }
    }
}
