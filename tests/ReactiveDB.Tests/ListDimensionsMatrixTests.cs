// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;

namespace ReactiveDB.Tests;

/// <summary>Checks rectangular three-dimensional shapes independently of scalar leaf values.</summary>
public sealed class ListDimensionsMatrixTests
{
    /// <summary>Rank of every generated rectangular array.</summary>
    private const int ExpectedRank = 3;

    /// <summary>Alternation period for mixed null scalar leaves.</summary>
    private const int NullPeriod = 2;

    /// <summary>Small positive widths keep every nested dimension observable.</summary>
    private static readonly int[] Widths = [1, 2, 3];

    /// <summary>All width combinations expose the selected one-based dimension consistently.</summary>
    /// <param name="nullLeaves">Whether scalar leaf values are all null.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task RectangularDimensionsAgreeAcrossMatrix(bool nullLeaves)
    {
        foreach (var outer in Widths)
        {
            foreach (var middle in Widths)
            {
                foreach (var inner in Widths)
                {
                    await CheckShapeAsync(outer, middle, inner, nullLeaves);
                }
            }
        }
    }

    /// <summary>Checks shape rank, bounds and position counts for each axis.</summary>
    /// <param name="outer">First dimension width.</param>
    /// <param name="middle">Second dimension width.</param>
    /// <param name="inner">Third dimension width.</param>
    /// <param name="nullLeaves">Whether scalar values are null.</param>
    /// <returns>Verification completion.</returns>
    private static async Task CheckShapeAsync(int outer, int middle, int inner, bool nullLeaves)
    {
        var source = Create(outer, middle, inner, nullLeaves);
        await Assert.That(SqlListDimensions.Rank((IList)source)).IsEqualTo((int?)ExpectedRank);
        int[] dimensions = [outer, middle, inner];
        for (var index = 0; index < dimensions.Length; index++)
        {
            var axis = index + 1;
            await Assert.That(SqlListDimensions.Length(source, axis)).IsEqualTo((int?)dimensions[index]);
            await Assert.That(SqlListDimensions.Lower(source, axis)).IsEqualTo((int?)1);
            await Assert.That(SqlListDimensions.Upper(source, axis)).IsEqualTo((int?)dimensions[index]);
            await Assert.That(SqlListDimensions.Positions(source, axis, CancellationToken.None)).IsEqualTo(dimensions[index]);
        }
    }

    /// <summary>Builds jagged CLR arrays with a rectangular SQL shape and scalar leaves.</summary>
    /// <param name="outer">First dimension width.</param>
    /// <param name="middle">Second dimension width.</param>
    /// <param name="inner">Third dimension width.</param>
    /// <param name="nullLeaves">Whether all leaves are SQL null.</param>
    /// <returns>Three-dimensional rectangular list.</returns>
    private static object?[] Create(int outer, int middle, int inner, bool nullLeaves)
    {
        var source = new object?[outer];
        for (var first = 0; first < outer; first++)
        {
            var rows = new object?[middle];
            source[first] = rows;
            for (var second = 0; second < middle; second++)
            {
                var leaves = new object?[inner];
                rows[second] = leaves;
                for (var third = 0; third < inner; third++)
                {
                    leaves[third] = nullLeaves || (third % NullPeriod == 0) ? null : third;
                }
            }
        }

        return source;
    }
}
