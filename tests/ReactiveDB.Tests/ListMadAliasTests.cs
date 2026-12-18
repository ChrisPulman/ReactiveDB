// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks list and array median absolute deviation equivalence.</summary>
public sealed class ListMadAliasTests
{
    /// <summary>Preserves exact deviations and null handling across names.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Aliases()
    {
        const double deviation = 3D;
        const int secondGroup = 2;
        await GroupingAssertions.CheckAsync(
            "SELECT array_mad([9007199254740992,9007199254740993,9007199254740994]), array_mad([NULL]),"
            + " array_mad([]), array_mad(NULL), array_mad([1.0,2.0,3.0,NULL])",
            [[1D, null, null, null, 1M]]);
        await GroupingAssertions.CheckAsync(
            "SELECT array_mad([1,3,7,99]), list_mad([1,3,7,99]), array_aggregate([1,3,7,99], 'mad'), array_aggr([1,3,7,99], 'mad')",
            [[deviation, deviation, deviation, deviation]]);
        await GroupingAssertions.CheckAsync(
            "SELECT g, mad(x), array_mad(list(x)) FROM (VALUES (1,1),(1,3),(1,7),(1,99),(2,NULL),(2,8)) t(g,x) GROUP BY g ORDER BY g",
            [[1, deviation, deviation], [secondGroup, 0D, 0D]]);
    }

    /// <summary>Rejects invalid array operands and arity.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Invalid()
    {
        await Assert.That(static async () => await new Database().Current.QuerySql("SELECT array_mad()", CancellationToken.None).SingleAsync()).Throws<FormatException>();
        await Assert.That(static async () => await new Database().Current.QuerySql("SELECT array_mad(['invalid'])", CancellationToken.None).SingleAsync()).Throws<FormatException>();
    }
}
