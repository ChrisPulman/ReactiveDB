// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies IEEE neighbors and sign bits through SQL.</summary>
public sealed class NextAfterTests
{
    /// <summary>Checks null propagation, equality, and sign detection.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Scalars()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT nextafter(0,1), nextafter(0,-1), nextafter(1,1), signbit(-1), signbit(0)",
            [[double.Epsilon, -double.Epsilon, 1D, true, false]]);
        await GroupingAssertions.CheckAsync("SELECT nextafter(NULL,1), nextafter(1,NULL), signbit(NULL)", [[null, null, null]]);
        await GroupingAssertions.CheckAsync("SELECT nextafter(CAST(1 AS FLOAT), CAST(2 AS FLOAT)) AS next_float", [[float.BitIncrement(1F)]]);
        foreach (var sql in new[] { "SELECT signbit('x')", "SELECT nextafter(1)", "SELECT nextafter(1,'x')", "SELECT signbit(1,2)" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        }
    }

    /// <summary>Tests precision, signed zeros, unordered pairs and infinities.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Mapped()
    {
        (object Start, object Target, object Expected)[] cases =
        [
            (0F, 1F, float.Epsilon),
            (0F, -1F, -float.Epsilon),
            (0F, 1D, double.Epsilon),
            (1D, 0F, double.BitDecrement(1D)),
            (0D, -0D, -0D),
            (-0F, 0F, 0F),
            (double.PositiveInfinity, 0D, double.MaxValue),
            (float.MinValue, float.NegativeInfinity, float.NegativeInfinity),
            (double.NaN, 1D, double.NaN),
            (1F, float.NaN, float.NaN),
        ];
        var columns = new Dictionary<string, Func<(object Start, object Target, object Expected), object?>> { ["a"] = static item => item.Start, ["b"] = static item => item.Target };
        var rows = await cases.ToAsyncEnumerable().QuerySql("SELECT nextafter(a,b) AS v, signbit(nextafter(a,b)) AS s FROM inputs", columns).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(cases.Length);
        for (var index = 0; index < rows.Length; index++)
        {
            var expected = cases[index].Expected;
            await Assert.That(rows[index]["v"]).IsEqualTo(expected);
            await Assert.That(rows[index]["s"]).IsEqualTo(double.IsNegative(Convert.ToDouble(expected, System.Globalization.CultureInfo.InvariantCulture)));
        }
    }
}
