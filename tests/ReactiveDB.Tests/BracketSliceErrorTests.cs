// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks malformed bracket slices and cast-token boundaries.</summary>
public sealed class BracketSliceErrorTests
{
    /// <summary>Rejects invalid steps, bounds, sources and slice structure.</summary>
    /// <param name="expression">Malformed or unsupported slice expression.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("[1,2,3][1:3:0]")]
    [Arguments("[1,2,3][1:3:]")]
    [Arguments("[1,2,3][:3:]")]
    [Arguments("[1,2,3][1:3:1:2]")]
    [Arguments("[1,2,3]['bad':2]")]
    [Arguments("[1,2,3][1:'bad']")]
    [Arguments("[1,2,3][1:3:'bad']")]
    [Arguments("(123)[1:2]")]
    [Arguments("(TRUE)[1:2]")]
    [Arguments("[1,2,3][1:[1]]")]
    [Arguments("[1,2,3][1:1e100]")]
    public async Task InvalidSlices(string expression) =>
        await Assert.That(async () => await new Database().Current.QuerySql($"SELECT {expression}", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();

    /// <summary>Accepts an omitted end marker and a positive step without treating the marker as a negative step.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OmittedEndWithStep()
    {
        const string sql = "SELECT ([1,2,3,4][:-:2])[1] AS first, ([1,2,3,4][:-:2])[2] AS second";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        const int second = 3;
        await Assert.That(row["first"]).IsEqualTo(1);
        await Assert.That(row["second"]).IsEqualTo(second);
    }

    /// <summary>Leaves double-colon casts inside bounds intact while parsing slice separators.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CastBoundsRemainExpressions()
    {
        const string sql = "SELECT ([1,2,3][1::INTEGER:2::INTEGER])[1] AS first, ([1,2,3][1::INTEGER:2::INTEGER])[2] AS second";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        const int second = 2;
        await Assert.That(row["first"]).IsEqualTo(1);
        await Assert.That(row["second"]).IsEqualTo(second);
    }
}
