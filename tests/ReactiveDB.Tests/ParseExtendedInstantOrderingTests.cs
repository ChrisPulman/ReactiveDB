// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks comparison and grouping of extended parsed instants.</summary>
public sealed class ParseExtendedInstantOrderingTests
{
    /// <summary>Five input rows, with three offset representations of the same instant.</summary>
    private const string Inputs = "WITH input AS (SELECT id, strptime(text, '%Y-%m-%d %H:%M:%S %z') AS instant FROM "
        + "(VALUES (1,'12000-01-01 00:00:00 +0000'),(2,'12000-01-01 02:00:00 +0200'),"
        + "(3,'11999-12-31 19:00:00 -0500'),(4,'12000-01-01 00:00:01 +0000'),"
        + "(5,'11999-12-31 23:59:59 +0000')) t(id,text)) ";

    /// <summary>Equivalent offsets compare equal and adjacent instants retain temporal order.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Comparison() => GroupingAssertions.CheckAsync(
        $"{Inputs}SELECT a.instant = b.instant, a.instant < c.instant, d.instant < a.instant, a.instant <> c.instant "
        + "FROM input a CROSS JOIN input b CROSS JOIN input c CROSS JOIN input d WHERE a.id = 1 AND b.id = 2 AND c.id = 4 AND d.id = 5",
        [[true, true, true, true]]);

    /// <summary>Equivalent instants share a group and a distinct key.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GroupingAndDistinct()
    {
        const long three = 3;
        await GroupingAssertions.CheckAsync($"{Inputs}SELECT COUNT(DISTINCT instant) FROM input", [[three]]);
        await GroupingAssertions.CheckAsync(
            $"{Inputs}SELECT COUNT(*) FROM input GROUP BY instant ORDER BY COUNT(*)",
            [[1L], [1L], [three]]);
    }

    /// <summary>Ordering and window ranks treat equal offset representations as peers.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public Task OrderingAndWindowPeers()
    {
        const int second = 2;
        const int third = 3;
        const int fourth = 4;
        const int fifth = 5;
        const long secondRank = 2;
        const long fifthRank = 5;
        const long thirdDenseRank = 3;
        return GroupingAssertions.CheckAsync(
            $"{Inputs}SELECT id, RANK() OVER (ORDER BY instant) AS position, DENSE_RANK() OVER (ORDER BY instant) AS dense FROM input ORDER BY instant, id",
            [[fifth, 1L, 1L], [1, secondRank, secondRank], [second, secondRank, secondRank],
             [third, secondRank, secondRank], [fourth, fifthRank, thirdDenseRank]]);
    }
}
