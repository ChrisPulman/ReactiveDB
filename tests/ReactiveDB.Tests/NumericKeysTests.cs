// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks nonfinite and wide numeric keys.</summary>
public sealed class NumericKeysTests
{
    /// <summary>Checks SQL NaN ordering and numeric grouping.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Nonfinite()
    {
        object[] inputs = [double.NaN, float.NaN, double.PositiveInfinity, float.PositiveInfinity, double.NegativeInfinity, 1E100, 1E100, 0D, -0D, 0, (Int128)0];
        var columns = new Dictionary<string, Func<object, object?>> { ["v"] = static row => row };
        var rows = await inputs.ToAsyncEnumerable().QuerySql("SELECT v, COUNT(*) AS n FROM inputs GROUP BY v ORDER BY v", columns).ToArrayAsync();
        const int groups = 5;
        await Assert.That(rows.Length).IsEqualTo(groups);
        await Assert.That(rows[0]["v"]).IsEqualTo(double.NegativeInfinity);
        await Assert.That(double.IsNaN((double)rows[^1]["v"]!)).IsTrue();
        await GroupingAssertions.CheckAsync("SELECT list_unique([CAST('NaN' AS DOUBLE),CAST('NaN' AS DOUBLE)]), CAST('NaN' AS DOUBLE)>CAST('Infinity' AS DOUBLE)", [[1, true]]);
    }

    /// <summary>Checks large mixed-wide comparisons in both directions.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task LargeWide()
    {
        const int exponent = 100;
        object[] inputs = [Math.ScaleB(1D, exponent), Int128.One << exponent, double.PositiveInfinity, double.NegativeInfinity];
        var columns = new Dictionary<string, Func<object, object?>> { ["v"] = static row => row };
        var rows = await inputs.ToAsyncEnumerable().QuerySql(
            "SELECT v = CAST('1267650600228229401496703205376' AS HUGEINT) AS e, "
            + "CAST('1267650600228229401496703205376' AS HUGEINT) = v AS r FROM inputs",
            columns).ToArrayAsync();
        await Assert.That((bool)rows[0]["e"]!).IsTrue();
        await Assert.That((bool)rows[0]["r"]!).IsTrue();
        const int infinityIndex = 2;
        await Assert.That((bool)rows[infinityIndex]["e"]!).IsFalse();
        await Assert.That((bool)rows[^1]["e"]!).IsFalse();
    }

    /// <summary>Preserves equality across widths and adjacent wide values.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Widths()
    {
        object[] inputs = [0.1M, 0.1D, 0.1F, 1, (Int128)1, 1M, 1D];
        var columns = new Dictionary<string, Func<object, object?>> { ["v"] = static row => row };
        var rows = await inputs.ToAsyncEnumerable().QuerySql("SELECT COUNT(*) AS n FROM inputs GROUP BY v", columns).ToArrayAsync();
        var expected = new HashSet<decimal>();
        foreach (var value in inputs)
        {
            _ = expected.Add(value is Int128 wide ? (decimal)wide : Convert.ToDecimal(value));
        }

        await Assert.That(rows.Length).IsEqualTo(expected.Count);
        object[] edges = [decimal.MaxValue, decimal.MaxValue - 1, Int128.MaxValue, Int128.MaxValue - 1];
        var separate = await edges.ToAsyncEnumerable().QuerySql("SELECT COUNT(*) AS n FROM inputs GROUP BY v", columns).ToArrayAsync();
        const int distinct = 4;
        await Assert.That(separate.Length).IsEqualTo(distinct);
    }
}
