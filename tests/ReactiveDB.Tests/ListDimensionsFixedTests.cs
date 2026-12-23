// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks dimension operations over fixed arrays and lists of fixed arrays.</summary>
public sealed class ListDimensionsFixedTests
{
    /// <summary>Rectangular fixed and mixed collection inputs.</summary>
    private const string Values = "[[1,2,3],[4,5,6]]";

    /// <summary>Outer dimension size.</summary>
    private const int OuterLength = 2;

    /// <summary>Inner dimension size.</summary>
    private const int InnerLength = 3;

    /// <summary>Dimension lengths, rank and bounds follow the declared outer-to-inner shape.</summary>
    /// <param name="declaration">Fixed or mixed collection declaration.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("INTEGER[3][2]")]
    [Arguments("INTEGER[3][]")]
    public async Task FixedAndMixedDimensions(string declaration)
    {
        var row = await new Database().Current.QuerySql(
            "SELECT array_length(a) AS outer_length, array_length(a,1) AS explicit_outer, array_length(a,2) AS inner_length, "
            + "array_ndims(a) AS rank, array_lower(a,1) AS lower_outer, array_lower(a,2) AS lower_inner, "
            + $"array_upper(a,1) AS upper_outer, array_upper(a,2) AS upper_inner FROM (SELECT CAST({Values} AS {declaration}) AS a) input",
            CancellationToken.None).SingleAsync();
        await Assert.That(row["outer_length"]).IsEqualTo(OuterLength);
        await Assert.That(row["explicit_outer"]).IsEqualTo(OuterLength);
        await Assert.That(row["inner_length"]).IsEqualTo(InnerLength);
        await Assert.That(row["rank"]).IsEqualTo(OuterLength);
        await Assert.That(row["lower_outer"]).IsEqualTo(1);
        await Assert.That(row["lower_inner"]).IsEqualTo(1);
        await Assert.That(row["upper_outer"]).IsEqualTo(OuterLength);
        await Assert.That(row["upper_inner"]).IsEqualTo(InnerLength);
    }

    /// <summary>Generated inner indices retain explicit relation and column aliases.</summary>
    /// <param name="declaration">Fixed or mixed collection declaration.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("INTEGER[3][2]")]
    [Arguments("INTEGER[3][]")]
    public async Task InnerGeneratedPositionsHaveAliases(string declaration)
    {
        var rows = await new Database().Current.QuerySql(
            $"SELECT positions.position FROM generate_subscripts(CAST({Values} AS {declaration}),2) AS positions(position) ORDER BY positions.position",
            CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(InnerLength);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["position"]).IsEqualTo(index + 1L);
        }
    }
}
