// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Compares variable window frames against an independent exhaustive oracle.</summary>
public sealed class WindowVariableDifferentialTests
{
    /// <summary>Repeated peers, changing offsets, and partition edges preserve aggregate results.</summary>
    /// <param name="unit">The SQL frame unit.</param>
    /// <returns>The test operation.</returns>
    [Test]
    [Arguments("ROWS")]
    [Arguments("GROUPS")]
    [Arguments("RANGE")]
    public async Task GeneratedFramesMatchOracle(string unit)
    {
        const int partitionCount = 3;
        const int partitionSize = 97;
        const int peerWidth = 3;
        const int keySpacing = 4;
        const int offsetCycle = 13;
        const int leftMultiplier = 7;
        const int rightMultiplier = 11;
        const int valueCycle = 19;
        const int valueShift = 9;
        const int builderCapacity = 16_000;
        var values = new int[partitionCount * partitionSize];
        var left = new int[values.Length];
        var right = new int[values.Length];
        var sql = new System.Text.StringBuilder(builderCapacity);
        _ = sql.Append("SELECT id, SUM(v) OVER (PARTITION BY p ORDER BY k ").Append(unit)
            .Append(" BETWEEN l PRECEDING AND r FOLLOWING) AS s, COUNT(*) OVER (PARTITION BY p ORDER BY k ")
            .Append(unit).Append(" BETWEEN l PRECEDING AND r FOLLOWING) AS n FROM (VALUES ");
        for (var id = 0; id < values.Length; id++)
        {
            var position = id % partitionSize;
            values[id] = (id % valueCycle) - valueShift;
            left[id] = (id * leftMultiplier) % offsetCycle;
            right[id] = (id * rightMultiplier) % offsetCycle;
            if (position % offsetCycle == 0)
            {
                left[id] = partitionSize;
                right[id] = partitionSize;
            }

            if (id != 0)
            {
                _ = sql.Append(',');
            }

            _ = sql.Append('(').Append(id).Append(',').Append(id / partitionSize).Append(',')
                .Append(position / peerWidth * keySpacing).Append(',').Append(values[id]).Append(',')
                .Append(left[id]).Append(',').Append(right[id]).Append(')');
        }

        _ = sql.Append(") t(id,p,k,v,l,r) ORDER BY id");
        var rows = await new Database().Current.QuerySql(sql.ToString(), CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(values.Length);
        for (var id = 0; id < values.Length; id++)
        {
            var (expectedSum, expectedCount) = CalculateExpected(unit, id, values, left, right);
            await Assert.That(rows[id]["s"]).IsEqualTo((decimal)expectedSum);
            await Assert.That(rows[id]["n"]).IsEqualTo(expectedCount);
        }
    }

    /// <summary>Scans every candidate independently of the window implementation.</summary>
    /// <param name="unit">Frame unit.</param>
    /// <param name="id">Source position.</param>
    /// <param name="values">Input readings.</param>
    /// <param name="left">Leading distances.</param>
    /// <param name="right">Trailing distances.</param>
    /// <returns>Sum and row count.</returns>
    private static (int Sum, long Count) CalculateExpected(string unit, int id, int[] values, int[] left, int[] right)
    {
        const int partitionSize = 97;
        const int peerWidth = 3;
        const int keySpacing = 4;
        var position = id % partitionSize;
        var partitionStart = id - position;
        var currentCoordinate = unit == "ROWS" ? position : position / peerWidth;
        if (unit == "RANGE")
        {
            currentCoordinate *= keySpacing;
        }

        long expectedCount = 0;
        var expectedSum = 0;
        for (var candidate = 0; candidate < partitionSize; candidate++)
        {
            var coordinate = unit == "ROWS" ? candidate : candidate / peerWidth;
            if (unit == "RANGE")
            {
                coordinate *= keySpacing;
            }

            if (coordinate < currentCoordinate - left[id] || coordinate > currentCoordinate + right[id])
            {
                continue;
            }

            expectedCount++;
            expectedSum += values[partitionStart + candidate];
        }

        return (expectedSum, expectedCount);
    }
}
