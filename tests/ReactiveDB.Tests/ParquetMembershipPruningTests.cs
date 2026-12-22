// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks conservative pruning for membership integer predicates.</summary>
public sealed class ParquetMembershipPruningTests
{
    /// <summary>Compares enabled and disabled scans and checks each group's pruning decision.</summary>
    /// <param name="predicate">Compound SQL predicate on the integer field.</param>
    /// <param name="decisions">Read or skipped decisions for the groups containing 1 and 42.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("x IN (1)", "RS")]
    [Arguments("x IN (42)", "SR")]
    [Arguments("x IN (1, 42)", "RR")]
    [Arguments("x IN (2, 3)", "SS")]
    [Arguments("x IN (-42, -1)", "SS")]
    [Arguments("x IN (-1, 42)", "SR")]
    [Arguments("x IN (1, 1, 1)", "RS")]
    [Arguments("x IN (1, NULL, 1)", "RS")]
    [Arguments("x IN (NULL, 42, NULL)", "SR")]
    [Arguments("x IN (NULL)", "SS")]
    [Arguments("x NOT IN (1)", "SR")]
    [Arguments("x NOT IN (42)", "RS")]
    [Arguments("x NOT IN (1, 42)", "SS")]
    [Arguments("x NOT IN (2, 3)", "RR")]
    [Arguments("x NOT IN (-42, -1)", "RR")]
    [Arguments("x NOT IN (-1, 42)", "RS")]
    [Arguments("x NOT IN (1, 1, 1)", "SR")]
    [Arguments("x NOT IN (1, NULL)", "SS")]
    [Arguments("x NOT IN (NULL, 42, NULL)", "SS")]
    [Arguments("x NOT IN (NULL)", "SS")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task MembershipDecisions(string predicate, string decisions) =>
        ParquetScanFixture.CheckAsync(predicate, decisions);
}
