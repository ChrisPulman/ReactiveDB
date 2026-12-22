// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks cumulative distribution with a secondary ordering.</summary>
public sealed class OrderedRankCumeTests
{
    /// <summary>Number of source rows.</summary>
    private const int RowCount = 6;

    /// <summary>Distribution for a complete frame.</summary>
    private const double Complete = 1D;

    /// <summary>Distribution for one of two rows.</summary>
    private const double Half = 0.5D;

    /// <summary>Distribution for one of three rows.</summary>
    private const double OneThird = 1D / 3D;

    /// <summary>Distribution for two of three rows.</summary>
    private const double TwoThirds = 2D / 3D;

    /// <summary>Includes all secondary-order peers within each sliding frame.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task CumeDist_DescendingSecondaryOrder_UsesFrameLocalPeerEnds()
    {
        const string sql = "SELECT id, CUME_DIST(ORDER BY v DESC) OVER "
            + "(ORDER BY id ROWS BETWEEN 2 PRECEDING AND CURRENT ROW) AS result "
            + "FROM (VALUES (1, 10), (2, 20), (3, 20), (4, 30), (5, 10), (6, 20)) t(id, v) ORDER BY id";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        double[] expected = [Complete, Half, TwoThirds, OneThird, Complete, TwoThirds];

        await Assert.That(rows.Length).IsEqualTo(RowCount);
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["id"]).IsEqualTo(index + 1);
            await Assert.That(rows[index]["result"]).IsEqualTo(expected[index]);
        }
    }
}
