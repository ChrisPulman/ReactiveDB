// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks variadic extrema and compatible comparison domains.</summary>
public sealed class ScalarExtremaTests
{
    /// <summary>Skips nulls and selects extrema in input order.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Values()
    {
        const int three = 3;
        const int two = 2;
        const decimal fractional = 2.5M;
        const decimal smaller = 1.5M;
        await GroupingAssertions.CheckAsync(
            "SELECT greatest(NULL,1,3,2), least(3,NULL,2,1), greatest(NULL,NULL), least(1), greatest('a','z'), least(true,false)",
            [[three, 1, null, 1, "z", false]]);
        await GroupingAssertions.CheckAsync(
            "SELECT greatest(1,2.5), least(CAST(2 AS BIGINT),1), greatest(CAST(2 AS DOUBLE),1), least(2,CAST(1 AS HUGEINT))",
            [[fractional, 1L, (double)two, (Int128)1]]);
        await GroupingAssertions.CheckAsync("SELECT greatest(1,CAST(2 AS DOUBLE))", [[(double)two]]);
        await GroupingAssertions.CheckAsync(
            "SELECT greatest(CAST(1 AS REAL),2), greatest(CAST(1 AS UBIGINT),2), least(1.5,2)",
            [[(double)two, (Int128)two, smaller]]);
    }

    /// <summary>Promotes dates to timestamps and compares other temporal values.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Temporal()
    {
        var date = DateOnly.Parse("2024-01-02", System.Globalization.CultureInfo.InvariantCulture);
        await GroupingAssertions.CheckAsync(
            "SELECT greatest(DATE '2024-01-01',TIMESTAMP '2024-01-02 00:00:00'), least(TIMESTAMP '2024-01-03 00:00:00',DATE '2024-01-02')",
            [[date.ToDateTime(TimeOnly.MinValue), date.ToDateTime(TimeOnly.MinValue)]]);
        await GroupingAssertions.CheckAsync(
            "SELECT greatest(INTERVAL '1 month', INTERVAL '29 days'), least(TIME '12:00:00',TIME '00:00:00')",
            [[new Interval(1, 0, 0), TimeOnly.MinValue]]);
    }

    /// <summary>Rejects missing operands and incompatible comparisons.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        await Assert.That(static async () => await new Database().Current.QuerySql("SELECT greatest()", CancellationToken.None).SingleAsync()).Throws<FormatException>();
        await Assert.That(static async () => await new Database().Current.QuerySql("SELECT least(1,'text')", CancellationToken.None).SingleAsync()).Throws<InvalidOperationException>();
    }
}
