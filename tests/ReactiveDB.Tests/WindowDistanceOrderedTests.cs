// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks secondary ordering when dynamic frame boundaries retreat.</summary>
public sealed class WindowDistanceOrderedTests
{
    /// <summary>Number of rows in the input partition.</summary>
    private const int RowCount = 4;

    /// <summary>First value among the equal secondary keys.</summary>
    private const int FirstPeer = 10;

    /// <summary>Second value among the equal secondary keys.</summary>
    private const int SecondPeer = 11;

    /// <summary>Value with the greatest secondary key.</summary>
    private const int Greatest = 30;

    /// <summary>Value in the final singleton frame.</summary>
    private const int FinalValue = 20;

    /// <summary>Rebuilds secondary ordinals after shrinking and backward-moving bounds.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task DynamicBoundsPreserveDuplicateSecondaryPeers()
    {
        const string sql = "SELECT id, FIRST_VALUE(v ORDER BY s) OVER (ORDER BY id ROWS BETWEEN p PRECEDING AND f FOLLOWING) AS first_value, "
            + "LAST_VALUE(v ORDER BY s) OVER (ORDER BY id ROWS BETWEEN p PRECEDING AND f FOLLOWING) AS last_value, "
            + "NTH_VALUE(v, 2 ORDER BY s) OVER (ORDER BY id ROWS BETWEEN p PRECEDING AND f FOLLOWING) AS second_value "
            + "FROM (VALUES (1,30,3,0,3),(2,10,1,0,0),(3,11,1,2,1),(4,20,2,0,0)) t(id,v,s,p,f) ORDER BY id";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        int[] expectedFirst = [FirstPeer, FirstPeer, FirstPeer, FinalValue];
        int[] expectedLast = [Greatest, FirstPeer, Greatest, FinalValue];
        int?[] expectedSecond = [SecondPeer, null, SecondPeer, null];
        for (var index = 0; index < rows.Length; index++)
        {
            await Assert.That(rows[index]["first_value"]).IsEqualTo(expectedFirst[index]);
            await Assert.That(rows[index]["last_value"]).IsEqualTo(expectedLast[index]);
            await Assert.That(rows[index]["second_value"]).IsEqualTo(expectedSecond[index]);
        }
    }
}
