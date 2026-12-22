// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks which WHERE clauses lower onto the batch filter kernels.</summary>
public sealed class SqlVectorizedPredicateTests
{
    /// <summary>Deepest supported parenthesis nesting.</summary>
    private const int MaximumDepth = 64;

    /// <summary>Slot of the third column.</summary>
    private const int ThirdSlot = 2;

    /// <summary>Supported clauses with their scratch selection counts.</summary>
    /// <param name="text">Predicate text.</param>
    /// <param name="buffers">Expected scratch selections.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("a IS NOT NULL", 0)]
    [Arguments("b is null", 0)]
    [Arguments("a > 1", 0)]
    [Arguments("1 < a", 0)]
    [Arguments(" a>=-5 ", 0)]
    [Arguments("a <= 1 AND b >= 2", 1)]
    [Arguments("a = 1 or b <> 2", 2)]
    [Arguments("a != 1 OR b < 2 AND c_1 > 3", 3)]
    [Arguments("2 >= a AND 3 <= b AND 4 = c_1 AND 5 > a", 3)]
    [Arguments("(a = 1) OR (b BETWEEN -1 AND 1)", 3)]
    [Arguments("a between 1 and 2", 1)]
    [Arguments("a = 9223372036854775807 OR a = -9223372036854775808", 2)]
    [Arguments("a IN (1)", 0)]
    [Arguments("a IN (1, -2, 1, NULL)", 0)]
    [Arguments("a NOT IN (9223372036854775807, -9223372036854775808)", 0)]
    [Arguments("a in (NULL)", 0)]
    [Arguments("NOT a > 1", 0)]
    [Arguments("NOT NOT a > 1", 0)]
    [Arguments("NOT NOT NOT a > 1", 0)]
    [Arguments("a NOT BETWEEN 1 AND 2", 2)]
    [Arguments("NOT (a = 1 AND b = 2)", 2)]
    [Arguments("NOT (a = 1 OR b = 2)", 1)]
    [Arguments("NOT (NOT (a = 1 OR b = 2))", 2)]
    public async Task Supported(string text, int buffers)
    {
        var predicate = SqlVectorizedPredicate.Parse(text, Resolve, out var reserved);
        await Assert.That(predicate).IsNotNull();
        await Assert.That(reserved).IsEqualTo(buffers);
    }

    /// <summary>Unsupported clauses keep the row engine.</summary>
    /// <param name="text">Predicate text.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments("a")]
    [Arguments("a IS NOT")]
    [Arguments("z IS NULL")]
    [Arguments("a >")]
    [Arguments("a + 1 > b")]
    [Arguments("1 > 2")]
    [Arguments("1 > z")]
    [Arguments("z > 1")]
    [Arguments("a LIKE 1")]
    [Arguments("a > 1.5")]
    [Arguments("a > -")]
    [Arguments("a > - 1")]
    [Arguments("a - 1 > 2")]
    [Arguments("a >> 1")]
    [Arguments("a ! 1")]
    [Arguments("a !> 1")]
    [Arguments("a ( 1")]
    [Arguments("a xy 1")]
    [Arguments("a abc 1")]
    [Arguments("a 7 1")]
    [Arguments("a => 1")]
    [Arguments("a = 'x'")]
    [Arguments("a = \"b\"")]
    [Arguments("a > 99999999999999999999")]
    [Arguments("(a > 1")]
    [Arguments("a > 1)")]
    [Arguments("a > 1 AND")]
    [Arguments("a BETWEEN z AND 2")]
    [Arguments("z BETWEEN 1 AND 2")]
    [Arguments("a BETWEEN 1 2")]
    [Arguments("a BETWEEN 1 AND z")]
    [Arguments("NOT")]
    [Arguments("NOT NOT")]
    [Arguments("NOT (a > 1")]
    [Arguments("a NOT")]
    [Arguments("a IN")]
    [Arguments("a IN ()")]
    [Arguments("a IN (1,)")]
    [Arguments("a IN (,1)")]
    [Arguments("a IN (1 2)")]
    [Arguments("a IN (1, 2")]
    [Arguments("a NOT IN")]
    [Arguments("a NOT IN (1,)")]
    [Arguments("a IN (1, b)")]
    [Arguments("a IN (1, 1.5)")]
    [Arguments("a IN (9223372036854775808)")]
    [Arguments("a IN (-9223372036854775809)")]
    [Arguments("a IN (1, 'x')")]
    public async Task Unsupported(string text) =>
        await Assert.That(SqlVectorizedPredicate.Parse(text, Resolve, out _)).IsNull();

    /// <summary>Nesting is bounded so that parsing cannot exhaust the stack.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NestingIsBounded()
    {
        await Assert.That(SqlVectorizedPredicate.Parse(Nest(MaximumDepth), Resolve, out _)).IsNotNull();
        await Assert.That(SqlVectorizedPredicate.Parse(Nest(MaximumDepth + 1), Resolve, out _)).IsNull();
    }

    /// <summary>Wraps a comparison in parentheses.</summary>
    /// <param name="depth">Nesting depth.</param>
    /// <returns>Predicate text.</returns>
    private static string Nest(int depth) => $"{new string('(', depth)}a = 1{new string(')', depth)}";

    /// <summary>Resolves three integer columns.</summary>
    /// <param name="name">Column name.</param>
    /// <returns>Slot, or -1.</returns>
    private static int Resolve(string name) => name switch
    {
        "a" => 0,
        "b" => 1,
        "c_1" => ThirdSlot,
        _ => -1,
    };
}
