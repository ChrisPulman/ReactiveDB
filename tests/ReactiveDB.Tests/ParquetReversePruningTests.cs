// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks conservative pruning for reverse integer predicates.</summary>
public sealed class ParquetReversePruningTests
{
    /// <summary>Compares enabled and disabled scans and checks each group's pruning decision.</summary>
    /// <param name="predicate">Compound SQL predicate on the integer field.</param>
    /// <param name="decisions">Read or skipped decisions for the groups containing 1 and 42.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("1 = x", "RS")]
    [Arguments("42 = x", "SR")]
    [Arguments("-1 = x", "SS")]
    [Arguments("1 <> x", "SR")]
    [Arguments("42 <> x", "RS")]
    [Arguments("-1 <> x", "RR")]
    [Arguments("1 != x", "SR")]
    [Arguments("42 != x", "RS")]
    [Arguments("-1 != x", "RR")]
    [Arguments("-1 < x", "RR")]
    [Arguments("1 < x", "SR")]
    [Arguments("2 < x", "SR")]
    [Arguments("42 < x", "SS")]
    [Arguments("43 < x", "SS")]
    [Arguments("-1 <= x", "RR")]
    [Arguments("1 <= x", "RR")]
    [Arguments("2 <= x", "SR")]
    [Arguments("42 <= x", "SR")]
    [Arguments("43 <= x", "SS")]
    [Arguments("-1 > x", "SS")]
    [Arguments("1 > x", "SS")]
    [Arguments("2 > x", "RS")]
    [Arguments("42 > x", "RS")]
    [Arguments("43 > x", "RR")]
    [Arguments("-1 >= x", "SS")]
    [Arguments("1 >= x", "RS")]
    [Arguments("2 >= x", "RS")]
    [Arguments("42 >= x", "RR")]
    [Arguments("43 >= x", "RR")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ReverseDecisions(string predicate, string decisions) =>
        ParquetScanFixture.CheckAsync(predicate, decisions);
}
