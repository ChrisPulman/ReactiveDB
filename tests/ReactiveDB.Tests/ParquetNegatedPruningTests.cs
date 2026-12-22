// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks conservative pruning for negated integer predicates.</summary>
public sealed class ParquetNegatedPruningTests
{
    /// <summary>Compares enabled and disabled scans and checks each group's pruning decision.</summary>
    /// <param name="predicate">Compound SQL predicate on the integer field.</param>
    /// <param name="decisions">Read or skipped decisions for the groups containing 1 and 42.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("NOT (x = 1)", "SR")]
    [Arguments("NOT x = 42", "RS")]
    [Arguments("NOT (x < 10)", "SR")]
    [Arguments("NOT (x > 10)", "RS")]
    [Arguments("NOT (x <= 1)", "SR")]
    [Arguments("NOT (x >= 42)", "RS")]
    [Arguments("NOT (x <> 1)", "RS")]
    [Arguments("NOT (x = 1 OR x = 42)", "SS")]
    [Arguments("NOT (x < 10 AND x > 0)", "SR")]
    [Arguments("NOT (x < 0 OR x > 50)", "RR")]
    [Arguments("NOT (x < 0 AND x > 50)", "RR")]
    [Arguments("NOT (x = 1) AND NOT (x = 42)", "SS")]
    [Arguments("NOT (x < 10) OR NOT (x > 10)", "RR")]
    [Arguments("NOT NOT (x = 1)", "RS")]
    [Arguments("NOT NOT NOT (x = 1)", "SR")]
    [Arguments("NOT (NOT (x = 1) OR x = 42)", "RS")]
    [Arguments("NOT (x = 1 AND NOT (x = 42))", "SR")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task NegatedDecisions(string predicate, string decisions) =>
        ParquetScanFixture.CheckAsync(predicate, decisions);
}
