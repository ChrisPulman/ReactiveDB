// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks predicate boundaries and conservative handling of unsupported syntax.</summary>
public sealed class ApplicationTablePredicateTests
{
    /// <summary>Schema for predicate extraction.</summary>
    private static readonly ApplicationTableColumn[] Columns =
    [
        new("id", typeof(int)),
        new("label", typeof(string)),
        new("_key", typeof(int))
    ];

    /// <summary>Skips a parenthesized conjunct but retains an independent simple conjunct.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BalancedParenthesesKeepIndependentConjunct()
    {
        const int expected = 2;
        var hints = SqlApplicationFilters.Parse("id = 2 AND (id = 1)", Columns);
        await Assert.That(hints.Length).IsEqualTo(1);
        await Assert.That(hints[0].Column).IsEqualTo(0);
        await Assert.That(hints[0].Value).IsEqualTo(expected);
    }

    /// <summary>Accepts an unquoted identifier beginning with an underscore.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LeadingUnderscoreIdentifier()
    {
        const int ordinal = 2;
        const int expected = 3;
        var hints = SqlApplicationFilters.Parse("_KEY >= 3", Columns);
        await Assert.That(hints.Length).IsEqualTo(1);
        await Assert.That(hints[0].Column).IsEqualTo(ordinal);
        await Assert.That(hints[0].Operator).IsEqualTo(">=");
        await Assert.That(hints[0].Value).IsEqualTo(expected);
    }

    /// <summary>Rejects ambiguous delimiters, invalid splits and incomplete comparisons.</summary>
    /// <param name="predicate">Predicate that cannot yield a safe hint.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("id = 1)")]
    [Arguments("\"id\" = 1")]
    [Arguments("`id` = 1")]
    [Arguments("[id] = 1")]
    [Arguments("id = 1;")]
    [Arguments("AND id = 1")]
    [Arguments("id = 1 AND AND id = 2")]
    [Arguments("id = 1 AND")]
    [Arguments("1 = id")]
    [Arguments("id ! 1")]
    [Arguments("label = 'a' 'b'")]
    public async Task AmbiguousPredicateReturnsNoHints(string predicate) =>
        await Assert.That(SqlApplicationFilters.Parse(predicate, Columns).Length).IsEqualTo(0);
}
