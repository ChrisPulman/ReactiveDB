// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks exclusion when row-dependent frames shrink and expand across peers.</summary>
public sealed class WindowVariableExclusionTests
{
    /// <summary>The projected sum column.</summary>
    private const string SumColumn = "total";

    /// <summary>The projected count column.</summary>
    private const string CountColumn = "n";

    /// <summary>Checks independently enumerated frames with each peer exclusion mode.</summary>
    /// <param name="unit">The frame coordinate system.</param>
    /// <param name="exclusion">The exclusion mode.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("ROWS", "CURRENT ROW")]
    [Arguments("ROWS", "GROUP")]
    [Arguments("ROWS", "TIES")]
    [Arguments("GROUPS", "CURRENT ROW")]
    [Arguments("GROUPS", "GROUP")]
    [Arguments("GROUPS", "TIES")]
    public async Task VariableBoundsExcludePeers(string unit, string exclusion)
    {
        int[] keys = [1, 1, 2, 2, 3, 3, 4, 4];
        int[] preceding = [0, 3, 0, 3, 0, 4, 0, 4];
        int[] following = [3, 0, 3, 0, 3, 0, 1, 0];
        const string source = " FROM (VALUES (1,1,0,3), (2,1,3,0), (3,2,0,3), (4,2,3,0),"
            + " (5,3,0,3), (6,3,4,0), (7,4,0,1), (8,4,4,0)) t(id,k,p,f) ORDER BY id";
        var frame = $" OVER (ORDER BY k {unit} BETWEEN p PRECEDING AND f FOLLOWING EXCLUDE {exclusion})";
        var sql = $"SELECT id, SUM(id){frame} AS {SumColumn}, COUNT(*){frame} AS {CountColumn}" + source;
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(keys.Length);
        int[] positions = [0, 1, 2, 3, 4, 5, 6, 7];
        var coordinates = unit == "ROWS" ? positions : keys;
        for (var current = 0; current < keys.Length; current++)
        {
            decimal expectedSum = 0;
            long expectedCount = 0;
            var coordinate = coordinates[current];
            for (var candidate = 0; candidate < keys.Length; candidate++)
            {
                var candidateCoordinate = coordinates[candidate];
                if (candidateCoordinate < coordinate - preceding[current] || candidateCoordinate > coordinate + following[current])
                {
                    continue;
                }

                if (IsExcluded(exclusion, candidate, current, keys))
                {
                    continue;
                }

                expectedSum += candidate + 1;
                expectedCount++;
            }

            await Assert.That(rows[current][CountColumn]).IsEqualTo(expectedCount);
            if (expectedCount == 0)
            {
                await Assert.That(rows[current][SumColumn]).IsNull();
            }
            else
            {
                await Assert.That(rows[current][SumColumn]).IsEqualTo(expectedSum);
            }
        }
    }

    /// <summary>Determines whether a candidate is removed by the requested exclusion.</summary>
    /// <param name="exclusion">The exclusion mode.</param>
    /// <param name="candidate">The candidate row index.</param>
    /// <param name="current">The current row index.</param>
    /// <param name="keys">The peer keys.</param>
    /// <returns>Whether the candidate is excluded.</returns>
    private static bool IsExcluded(string exclusion, int candidate, int current, int[] keys)
    {
        var peer = keys[candidate] == keys[current];
        return exclusion switch
        {
            "CURRENT ROW" => candidate == current,
            "GROUP" => peer,
            _ => peer && candidate != current,
        };
    }
}
