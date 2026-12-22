// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.Tests;

/// <summary>Checks locally ordered ranking within partitioned running frames.</summary>
public sealed class OrderedRankPartitionTests
{
    /// <summary>Second position.</summary>
    private const long Two = 2;

    /// <summary>Third position.</summary>
    private const long Three = 3;

    /// <summary>Partitions of different sizes with peer rows in the outer ordering.</summary>
    private const string Inputs = "FROM (VALUES ('a',1,30),('a',2,10),('a',2,20),('a',3,20),('b',1,40),('b',1,10),('b',2,30),('c',1,10)) t(p,id,v) ORDER BY p,id,v";

    /// <summary>Ranks each current value among its running frame, including all outer peers.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task RankResetsAtPartitionBoundaries() =>
        GroupingAssertions.CheckAsync(
            $"SELECT p, RANK(ORDER BY v) OVER (PARTITION BY p ORDER BY id) AS r {Inputs}",
            [["a", 1L], ["a", 1L], ["a", Two], ["a", Two], ["b", 1L], ["b", Two], ["b", Two], ["c", 1L]]);

    /// <summary>Numbers current rows in local value order within each running frame.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Task RowNumberResetsAtPartitionBoundaries() =>
        GroupingAssertions.CheckAsync(
            $"SELECT p, ROW_NUMBER(ORDER BY v) OVER (PARTITION BY p ORDER BY id) AS r {Inputs}",
            [["a", 1L], ["a", 1L], ["a", Two], ["a", Three], ["b", 1L], ["b", Two], ["b", Two], ["c", 1L]]);
}
