// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks text positions and boundary predicates.</summary>
public sealed class TextPositionTests
{
    /// <summary>Checks ordinal matching and Unicode scalar positions.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task PositionsAndBoundaries()
    {
        const long sixth = 6;
        const long second = 2;
        await GroupingAssertions.CheckAsync(
            "SELECT instr('a😀é😀x','x'), strpos('é😀a','😀'), instr('abc','z'), strpos('abc',''), instr('',''), "
            + "prefix('Abc','A'), suffix('Abc','bc'), prefix('abc',''), suffix('abc',''), prefix('abc','B'), suffix('abc','C')",
            [[sixth, second, 0L, 1L, 1L, true, true, true, true, false, false]]);
        await GroupingAssertions.CheckAsync(
            "SELECT instr(NULL,'a'), instr('a',NULL), strpos(NULL,'a'), strpos('a',NULL), "
            + "prefix(NULL,'a'), prefix('a',NULL), suffix(NULL,'a'), suffix('a',NULL)",
            [[null, null, null, null, null, null, null, null]]);
    }

    /// <summary>Rejects wrong argument counts during binding.</summary>
    /// <param name="expression">Invalid expression.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("instr('a')")]
    [Arguments("strpos('a','b','c')")]
    [Arguments("prefix('a')")]
    [Arguments("suffix('a','b','c')")]
    public async Task Invalid(string expression) =>
        await Assert.That(() => new Database().Current.QuerySql($"SELECT {expression}", CancellationToken.None)).Throws<FormatException>();
}
