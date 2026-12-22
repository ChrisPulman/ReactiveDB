// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks conservative pruning for compound integer predicates.</summary>
public sealed class ParquetCompoundPruningTests
{
    /// <summary>Compares enabled and disabled scans and checks each group's pruning decision.</summary>
    /// <param name="predicate">Compound SQL predicate on the integer field.</param>
    /// <param name="decisions">Read or skipped decisions for the groups containing 1 and 42.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("x = 1 OR x = 42 AND x > 10", "RR")]
    [Arguments("(x = 1 OR x = 42) AND x > 10", "SR")]
    [Arguments("x = 1 AND x > 10 OR x = 42", "SR")]
    [Arguments("x = 1 AND (x > 10 OR x = 42)", "SS")]
    [Arguments("x = 99 OR (x = 42 AND x < 50)", "SR")]
    [Arguments("(x = 1 AND x <= 1) OR (x = 42 AND x >= 42)", "RR")]
    [Arguments("(x <> 1 AND x < 42) OR (x > 42 AND x != 42)", "SS")]
    [Arguments("x >= 1 AND (x < 2 OR (x > 40 AND x <= 42))", "RR")]
    [Arguments("(x = 1 OR x = 2) AND (x = 42 OR x = 43)", "SS")]
    [Arguments("x < 0 OR x > 100", "SS")]
    [Arguments("x >= 1 AND x <= 42", "RR")]
    [Arguments("x >= 42 AND x <= 42", "SR")]
    [Arguments("(((x = 1))) OR ((x = 2) AND (x = 42))", "RS")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CompoundDecisions(string predicate, string decisions) =>
        ParquetScanFixture.CheckAsync(predicate, decisions);
}
