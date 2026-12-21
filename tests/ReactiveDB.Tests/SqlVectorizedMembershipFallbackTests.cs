// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Ensures unsupported membership predicates retain scalar evaluation.</summary>
public sealed class SqlVectorizedMembershipFallbackTests
{
    /// <summary>Rejects malformed lists, unsupported operands and incompatible storage domains.</summary>
    /// <param name="sql">Predicate text.</param>
    /// <param name="real">Whether the input column stores reals.</param>
    /// <param name="text">Whether the input column stores text.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("a IN ()", false, false)]
    [Arguments("a IN (1,)", false, false)]
    [Arguments("a IN (,1)", false, false)]
    [Arguments("a IN (1 2)", false, false)]
    [Arguments("a IN (1,2", false, false)]
    [Arguments("a IN (1,2))", false, false)]
    [Arguments("a NOT IN", false, false)]
    [Arguments("a IN (b)", false, false)]
    [Arguments("a IN (SELECT a FROM rows)", false, false)]
    [Arguments("missing IN (1,2)", false, false)]
    [Arguments("a IN (1 + 1,2)", false, false)]
    [Arguments("a IN ('1',2)", false, false)]
    [Arguments("a IN (1.5,2)", false, false)]
    [Arguments("a IN (9223372036854775808)", false, false)]
    [Arguments("a IN (-9223372036854775809)", false, false)]
    [Arguments("a IN (999999999999999999999999999999999999999)", false, false)]
    [Arguments("a IN (TRUE,FALSE)", false, false)]
    [Arguments("a IN (X'00')", false, false)]
    [Arguments("a IN (1,'two')", false, true)]
    [Arguments("a IN (1,2)", false, true)]
    [Arguments("a IN ('one','unterminated)", false, true)]
    [Arguments("a IN ('one') COLLATE NOCASE", false, true)]
    [Arguments("a IN ('1','2')", true, false)]
    [Arguments("a IN (1,'2')", true, false)]
    [Arguments("a IN (1,2) AND b = 1", false, false)]
    [Arguments("a IN (1,2) OR b IN (3)", false, false)]
    public async Task UnsupportedMembershipFallsBack(string sql, bool real, bool text)
    {
        var predicate = SqlVectorizedPredicate.Parse(
            sql,
            static name => name == "a" ? 0 : -1,
            out _,
            _ => real,
            _ => text);
        await Assert.That(predicate).IsNull();
    }
}
