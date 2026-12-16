// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks cross products and dot aliases.</summary>
public sealed class CrossProductTests
{
    /// <summary>Checks orientation, zero, signs and null propagation.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Products()
    {
        await GroupingAssertions.CheckAsync(
            "SELECT array_cross_product([1,0,0],[0,1,0])[3], array_cross_product([0,1,0],[1,0,0])[3], "
            + "array_cross_product([1,2,3],[1,2,3])[1], array_cross_product(NULL,[1]), array_cross_product([1],NULL), "
            + "list_negative_dot_product([1],[1]), array_negative_dot_product([1],[1])",
            [[1D, -1D, 0D, null, null, -1D, -1D]]);
        await GroupingAssertions.CheckAsync("SELECT array_cross_product([0,1,0],[0,0,1])[1], array_cross_product([0,0,1],[1,0,0])[2]", [[1D, 1D]]);
    }

    /// <summary>Preserves IEEE results for overflow and nonfinite components.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Nonfinite()
    {
        double[][] inputs = [[double.MaxValue, double.MaxValue, 0], [double.PositiveInfinity, 1, 0], [double.NaN, 1, 0]];
        var columns = new Dictionary<string, Func<double[], object?>> { ["v"] = static row => row };
        var rows = await inputs.ToAsyncEnumerable().QuerySql(
            "SELECT array_cross_product(v,[0,2,0])[3] AS z FROM inputs",
            columns).ToArrayAsync();
        await Assert.That(rows[0]["z"]).IsEqualTo(double.PositiveInfinity);
        await Assert.That(rows[1]["z"]).IsEqualTo(double.PositiveInfinity);
        const int last = 2;
        await Assert.That(double.IsNaN((double)rows[last]["z"]!)).IsTrue();
    }

    /// <summary>Rejects wrong sizes and null components.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        foreach (var args in new[] { "[],[1,2,3]", "[1,2,3],[]", "[NULL,1,2],[1,2,3]", "1,[1,2,3]", "[1,2,3],1" })
        {
            await Assert.That(async () => await new Database().Current.QuerySql($"SELECT array_cross_product({args})", CancellationToken.None).SingleAsync()).Throws<FormatException>();
        }
    }
}
