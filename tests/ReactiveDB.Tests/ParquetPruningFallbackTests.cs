// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks conservative pruning for fallback integer predicates.</summary>
public sealed class ParquetPruningFallbackTests
{
    /// <summary>Long membership lists remain on the residual path.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public Task OversizedMembership()
    {
        const int count = 70;
        var predicate = $"x IN ({string.Concat(Enumerable.Repeat("2,", count))}42)";
        return ParquetScanFixture.CheckAsync(predicate, "RR");
    }

    /// <summary>Compares enabled and disabled scans and checks each group's pruning decision.</summary>
    /// <param name="predicate">Compound SQL predicate on the integer field.</param>
    /// <param name="decisions">Read or skipped decisions for the groups containing 1 and 42.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("TRUE", "RR")]
    [Arguments("x = 42 OR x IS NULL", "RR")]
    [Arguments("x + 1 = 43", "RR")]
    [Arguments("x % 2 = 0", "RR")]
    [Arguments("CAST(x AS DECIMAL(8,2)) > 10", "RR")]
    [Arguments("x = CAST(42 AS DECIMAL(8,2))", "RR")]
    [Arguments("abs(x) = 42", "RR")]
    [Arguments("x = (SELECT 42)", "RR")]
    [Arguments("x = 42 OR abs(x) = 1", "RR")]
    [Arguments("x = 42 AND abs(x) = 42", "RR")]
    [Arguments("abs(x) = 42 AND x = 42", "RR")]
    [Arguments("x > 100 AND x + 1 > 100", "RR")]
    [Arguments("x > 100 OR x + 1 > 100", "RR")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task FallbackDecisions(string predicate, string decisions) =>
        ParquetScanFixture.CheckAsync(predicate, decisions);
}
