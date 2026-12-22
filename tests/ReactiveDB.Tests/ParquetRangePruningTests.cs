// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks conservative pruning for range integer predicates.</summary>
public sealed class ParquetRangePruningTests
{
    /// <summary>Compares enabled and disabled scans and checks each group's pruning decision.</summary>
    /// <param name="predicate">Compound SQL predicate on the integer field.</param>
    /// <param name="decisions">Read or skipped decisions for the groups containing 1 and 42.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("x BETWEEN 1 AND 1", "RS")]
    [Arguments("x BETWEEN 42 AND 42", "SR")]
    [Arguments("x BETWEEN 1 AND 42", "RR")]
    [Arguments("x BETWEEN 2 AND 41", "SS")]
    [Arguments("x BETWEEN 2 AND 42", "SR")]
    [Arguments("x BETWEEN 1 AND 41", "RS")]
    [Arguments("x BETWEEN -2147483648 AND 2147483647", "RR")]
    [Arguments("x BETWEEN 42 AND 1", "SS")]
    [Arguments("x NOT BETWEEN 1 AND 1", "SR")]
    [Arguments("x NOT BETWEEN 42 AND 42", "RS")]
    [Arguments("x NOT BETWEEN 1 AND 42", "SS")]
    [Arguments("x NOT BETWEEN 2 AND 41", "RR")]
    [Arguments("x NOT BETWEEN 42 AND 1", "RR")]
    [Arguments("x BETWEEN 1 AND 42 AND x > 1", "SR")]
    [Arguments("x BETWEEN 1 AND 1 OR x = 42", "RR")]
    [Arguments("(x BETWEEN 1 AND 1) OR (x BETWEEN 42 AND 42)", "RR")]
    [Arguments("(x BETWEEN 1 AND 1) AND x = 42", "SS")]
    [Arguments("NOT (x BETWEEN 1 AND 1)", "SR")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RangeDecisions(string predicate, string decisions) =>
        ParquetScanFixture.CheckAsync(predicate, decisions);
}
