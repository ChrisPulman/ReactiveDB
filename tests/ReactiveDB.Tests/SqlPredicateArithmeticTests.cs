// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks conservative arithmetic operand rewriting in predicates.</summary>
public sealed class SqlPredicateArithmeticTests
{
    /// <summary>Preserves predicate syntax while replacing complete arithmetic operands.</summary>
    /// <param name="text">Original predicate.</param>
    /// <param name="expected">Expected rewritten predicate.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("a+1>=b*2", "s0>=s1")]
    [Arguments("(a+1>0 AND b-2<3) OR NOT c/2 IS NULL", "(s0>0 AND s1<3) OR NOT s2 IS NULL")]
    [Arguments("a//2 BETWEEN -2 AND 3 OR a%2 IN (0,1)", "s0 BETWEEN -2 AND 3 OR s1 IN (0,1)")]
    [Arguments("(a+(b*2))<-3", "s0<-3")]
    [Arguments("label='a+1' AND a+2>0", "label='a+1' AND s0>0")]
    public async Task RewriteOperands(string text, string expected)
    {
        var ordinal = 0;
        var result = SqlPredicateArithmetic.Rewrite(text, _ =>
        {
            var name = $"s{ordinal}";
            ordinal++;
            return name;
        });
        await Assert.That(result).IsEqualTo(expected);
    }

    /// <summary>Retains scalar fallback for functions, unsupported operands and plain predicates.</summary>
    /// <param name="text">Original predicate.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("a>1")]
    [Arguments("abs(a)+1>0")]
    [Arguments("a+")]
    [Arguments("(a+1>0")]
    [Arguments(")a+1>0(")]
    [Arguments("a+1>0")]
    public async Task Fallback(string text)
    {
        var calls = 0;
        var result = SqlPredicateArithmetic.Rewrite(text, _ =>
        {
            calls++;
            return null;
        });
        await Assert.That(result).IsNull();
        await Assert.That(calls).IsEqualTo(text == "a+1>0" ? 1 : 0);
    }

    /// <summary>Rejects excessive unary nesting before passing an operand to the binder.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnaryDepthGuard()
    {
        const int signs = 70;
        var calls = 0;
        var result = SqlPredicateArithmetic.Rewrite($"{new string('-', signs)}a", _ =>
        {
            calls++;
            return "synthetic";
        });
        await Assert.That(result).IsNull();
        await Assert.That(calls).IsEqualTo(0);
    }
}
