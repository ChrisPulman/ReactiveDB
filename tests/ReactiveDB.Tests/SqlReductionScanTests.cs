// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks detection of reductions in SQL expressions.</summary>
public sealed class SqlReductionScanTests
{
    /// <summary>All aggregate names are recognized without regard to case.</summary>
    /// <returns>Test operation.</returns>
    [Test]
    public async Task RecognizesEveryAggregateName()
    {
        foreach (var name in SqlGrammar.AggregateNames.Split('|'))
        {
            await Assert.That(SqlGrammar.HasReduction($"coalesce({name.ToUpperInvariant()} \t(value), 0)")).IsTrue();
        }
    }

    /// <summary>Special group and ordered-set reductions are recognized.</summary>
    /// <param name="expression">Expression containing a reduction.</param>
    /// <returns>Test operation.</returns>
    [Test]
    [Arguments("grouping(a)")]
    [Arguments("GROUPING_ID (a, b)")]
    [Arguments("percentile_cont(0.5) WITHIN GROUP (ORDER BY value)")]
    [Arguments("PERCENTILE_DISC\n(0.5) WITHIN GROUP (ORDER BY value)")]
    [Arguments("coalesce(abs(sum(value)), 0)")]
    [Arguments("'sum(x)' || max(value)")]
    public async Task RecognizesNestedAndSpecialReductions(string expression) =>
        await Assert.That(SqlGrammar.HasReduction(expression)).IsTrue();

    /// <summary>Quoted strings, identifiers, word suffixes and non-call names are ignored.</summary>
    /// <param name="expression">Expression without a reduction call.</param>
    /// <returns>Test operation.</returns>
    [Test]
    [Arguments("'sum(value)'")]
    [Arguments("\"sum(value)\"")]
    [Arguments("'a '' max(value) '' b'")]
    [Arguments("\"a \"\" max(value) \"\" b\"")]
    [Arguments("coalesce('sum(x)', \"count(y)\")")]
    [Arguments("")]
    [Arguments("sum")]
    [Arguments("sum + count")]
    [Arguments("summary(value)")]
    [Arguments("presum(value)")]
    [Arguments("_sum(value)")]
    [Arguments("1sum(value)")]
    [Arguments("éSum(value)")]
    [Arguments("中sum(value)")]
    [Arguments("a\u0301sum(value)")]
    [Arguments("‿sum(value)")]
    [Arguments("sum_name(value)")]
    [Arguments("grouping_ids(value)")]
    [Arguments("percentile_continuous(value)")]
    public async Task IgnoresQuotedAndNonCallNames(string expression) =>
        await Assert.That(SqlGrammar.HasReduction(expression)).IsFalse();

    /// <summary>Detection is lexical even for incomplete or otherwise invalid SQL.</summary>
    /// <param name="expression">Incomplete expression.</param>
    /// <param name="expected">Expected detection result.</param>
    /// <returns>Test operation.</returns>
    [Test]
    [Arguments("sum(", true)]
    [Arguments("abs(sum(", true)]
    [Arguments("'unterminated sum(value)", true)]
    [Arguments("\"unterminated sum(value)", true)]
    [Arguments("sum )", false)]
    [Arguments("'unterminated text", false)]
    [Arguments("-sum(value)", true)]
    [Arguments("😀sum(value)", true)]
    public async Task ScansInvalidExpressionsWithoutParsing(string expression, bool expected) =>
        await Assert.That(SqlGrammar.HasReduction(expression)).IsEqualTo(expected);
}
