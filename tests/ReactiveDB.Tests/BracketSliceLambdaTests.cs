// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks bracket slices inside list lambdas and captured bound expressions.</summary>
public sealed class BracketSliceLambdaTests
{
    /// <summary>The expected first selected value.</summary>
    private const int Two = 2;

    /// <summary>The expected nested captured value.</summary>
    private const int Three = 3;

    /// <summary>The expected value from the second transformed list.</summary>
    private const int Five = 5;

    /// <summary>Transforms nested lists using captured row bounds and arithmetic within each slice.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TransformCapturesSliceBounds()
    {
        const string sql = "SELECT list_transform(items, lambda xs: xs[(start + 1):(finish - 1)])[1][1] AS first, "
            + "list_transform(items, lambda xs: xs[(start + 1):(finish - 1)])[2][1] AS second "
            + "FROM (VALUES ([[1,2,3],[4,5,6]],1,3)) t(items,start,finish)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["first"]).IsEqualTo(Two);
        await Assert.That(row["second"]).IsEqualTo(Five);
    }

    /// <summary>Filter lambdas evaluate sliced list values and exclude null or empty slice results.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FilterUsesSlicesAndCapturedThreshold()
    {
        const string sql = "SELECT list_filter(items, lambda xs: xs[2:3][1] > threshold)[1][1] AS selected "
            + "FROM (VALUES ([[1,2,3],[4,5,6],[],NULL],3)) t(items,threshold)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        const int selected = 4;
        await Assert.That(row["selected"]).IsEqualTo(selected);
    }

    /// <summary>Nested lambdas retain outer parameters when slice bounds also use inner parameters.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NestedLambdasCaptureArithmeticBounds()
    {
        const string sql = "SELECT list_transform([1,2], lambda outer_value: "
            + "list_transform([1], lambda inner_value: items[(outer_value + inner_value):(outer_value + inner_value + 1)]))[2][1][1] AS value "
            + "FROM (VALUES ([1,2,3,4])) t(items)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["value"]).IsEqualTo(Three);
    }
}
