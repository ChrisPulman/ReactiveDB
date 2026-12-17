// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks large calendar units and their supported aliases.</summary>
public sealed class LargeCalendarTests
{
    /// <summary>Checks ordinal boundaries and alias equivalence.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Extraction()
    {
        const int decade = 200;
        const int century = 20;
        const int nextCentury = 21;
        const int millennium = 2;
        const int nextMillennium = 3;
        await GroupingAssertions.CheckAsync(
            "SELECT decade(DATE '2000-01-01'), century(DATE '2000-01-01'), century(DATE '2001-01-01'), millennium(DATE '2000-01-01'), millennium(DATE '2001-01-01')",
            [[decade, century, nextCentury, millennium, nextMillennium]]);
        foreach (var unit in new[] { "millennium", "millenniums", "millennia", "millenium", "mil", "mils", "century", "centuries", "cent", "c", "decade", "decades", "dec", "decs" })
        {
            var row = await new Database().Current.QuerySql(
                $"SELECT date_part('{unit}',DATE '2024-06-01') AS a, extract({unit} FROM DATE '2024-06-01') AS b",
                CancellationToken.None).SingleAsync();
            await Assert.That(row["a"]).IsEqualTo(row["b"]);
        }

        await GroupingAssertions.CheckAsync("SELECT century(NULL)", [[null]]);
    }

    /// <summary>Truncates dates and timestamps while rejecting out-of-range year zero.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Truncation()
    {
        var boundary = DateOnly.Parse("2000-01-01", System.Globalization.CultureInfo.InvariantCulture);
        await GroupingAssertions.CheckAsync(
            "SELECT date_trunc('millennia',DATE '2024-06-01'), date_trunc('cent',TIMESTAMP '2024-06-01 12:34:56')",
            [[boundary, boundary.ToDateTime(TimeOnly.MinValue)]]);
        var decade = DateOnly.Parse("2020-01-01", System.Globalization.CultureInfo.InvariantCulture);
        await GroupingAssertions.CheckAsync("SELECT date_trunc('dec',DATE '2024-06-01')", [[decade]]);
        foreach (var sql in new[] { "SELECT date_trunc('century',DATE '0001-01-01')", "SELECT date_part('invalid',DATE '2024-01-01')" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync()).Throws<FormatException>();
        }
    }
}
