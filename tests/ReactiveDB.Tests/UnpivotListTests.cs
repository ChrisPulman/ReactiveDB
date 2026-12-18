// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies unpivot list construction and widening.</summary>
public sealed class UnpivotListTests
{
    /// <summary>Preserves nulls, empty lists and common numeric types.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Values() => GroupingAssertions.CheckAsync(
            "SELECT array_length(unpivot_list()), unpivot_list(NULL)[1], unpivot_list(1,NULL)[2], "
            + "unpivot_list(1,2::BIGINT)[1], unpivot_list(1,2.5)[1], unpivot_list('a','b')[2], "
            + "unpivot_list([1],[2.5])[1][1]",
            [[0, null, null, 1L, 1M, "b", 1M]]);

    /// <summary>Identifies incompatible source columns in the error.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Incompatible() =>
        await Assert.That(static async () => await new Database().Current
            .QuerySql("SELECT unpivot_list(1,'a')", CancellationToken.None).ToArrayAsync())
            .Throws<FormatException>().WithMessage("UNPIVOT_LIST cannot combine source types; use an explicit CAST.");

    /// <summary>Accepts the wider pivot spelling with expansion.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Wider() => GroupingAssertions.CheckAsync(
        "PIVOT_WIDER (VALUES ('a',1)) t(k,n) ON k USING SUM(n)",
        [[1M]]);
}
