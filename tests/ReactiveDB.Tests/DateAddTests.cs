// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks DATE_ADD shares operator semantics.</summary>
public sealed class DateAddTests
{
    /// <summary>Checks integer days, interval promotion and calendar clipping.</summary>
    /// <param name="expression">Operands.</param>
    /// <param name="expected">Expected temporal value.</param>
    /// <param name="date">Whether the output retains DATE.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("DATE '2024-02-28',1", "2024-02-29", true)]
    [Arguments("1,DATE '2024-02-28'", "2024-02-29", true)]
    [Arguments("DATE '2024-03-01',-1", "2024-02-29", true)]
    [Arguments("DATE '2024-01-31',INTERVAL '1 month'", "2024-02-29", false)]
    [Arguments("INTERVAL '1 month',DATE '2024-01-31'", "2024-02-29", false)]
    [Arguments("DATE '2024-02-29',INTERVAL '1 year'", "2025-02-28", false)]
    [Arguments("TIMESTAMP '2024-01-31 12:30:00',INTERVAL '1 month 1 hour'", "2024-02-29 13:30:00", false)]
    [Arguments("DATE '2024-01-01',INTERVAL '-1 microsecond'", "2023-12-31 23:59:59.999999", false)]
    public async Task Calendar(string expression, string expected, bool date)
    {
        var row = await new Database().Current.QuerySql($"SELECT date_add({expression}) AS d", CancellationToken.None).SingleAsync();
        object value = date
            ? DateOnly.Parse(expected, System.Globalization.CultureInfo.InvariantCulture)
            : DateTime.Parse(expected, System.Globalization.CultureInfo.InvariantCulture);
        await Assert.That(row["d"]).IsEqualTo(value);
    }

    /// <summary>Checks clocks, intervals and null propagation.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Other()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT date_add(TIME '23:30:00',INTERVAL '1 hour'), date_add(NULL,1), date_add(DATE '2024-01-01',NULL)",
            [[TimeOnly.Parse("00:30:00", System.Globalization.CultureInfo.InvariantCulture), null, null]]);
        var row = await new Database().Current.QuerySql(
            "SELECT date_add(INTERVAL '1 day',INTERVAL '2 hours') AS d",
            CancellationToken.None).SingleAsync();
        const long hours = 7_200_000_000;
        await Assert.That(row["d"]).IsEqualTo(new Interval(0, 1, hours));
    }

    /// <summary>Rejects invalid signatures and unsupported offsets.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        foreach (var sql in new[] { "SELECT date_add(DATE '2024-01-01')", "SELECT date_add(DATE '2024-01-01',1.5)", "SELECT date_add(TIMESTAMP '2024-01-01',1)" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();
        }

        await Assert.That(static async () => await new Database().Current.QuerySql(
            "SELECT date_add(DATE '1970-01-01' + 2147483646,1)",
            CancellationToken.None).SingleAsync()).Throws<OverflowException>();
    }
}
