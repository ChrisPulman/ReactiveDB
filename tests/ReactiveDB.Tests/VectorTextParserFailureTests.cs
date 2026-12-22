// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks unsupported text predicate shapes decline vector lowering.</summary>
public sealed class VectorTextParserFailureTests
{
    /// <summary>The ordinal text slot.</summary>
    private const int TextSlot = 0;

    /// <summary>The numeric slot that cannot supply text operands.</summary>
    private const int NumericSlot = 1;

    /// <summary>Malformed or unsupported text function operands leave the complete predicate on the row engine.</summary>
    /// <param name="predicate">Unsupported predicate shape.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("STARTS_WITH")]
    [Arguments("STARTS_WITH s, 'a'")]
    [Arguments("STARTS_WITH(s,'a'")]
    [Arguments("STARTS_WITH()")]
    [Arguments("STARTS_WITH(s)")]
    [Arguments("STARTS_WITH(s,'a','b')")]
    [Arguments("STARTS_WITH(s,)")]
    [Arguments("STARTS_WITH(,'a')")]
    [Arguments("STARTS_WITH(s,1)")]
    [Arguments("STARTS_WITH(s,NULL)")]
    [Arguments("STARTS_WITH(1,'a')")]
    [Arguments("STARTS_WITH(n,'a')")]
    [Arguments("STARTS_WITH(missing,'a')")]
    [Arguments("STARTS_WITH(s,n)")]
    [Arguments("STARTS_WITH(s,missing)")]
    [Arguments("STARTS_WITH(upper(s),'a')")]
    [Arguments("STARTS_WITH(s,upper(s))")]
    [Arguments("CONTAINS('a',s)")]
    [Arguments("LENGTH() = 1")]
    [Arguments("LENGTH(s,s) = 1")]
    [Arguments("LENGTH(n) = 1")]
    [Arguments("LENGTH(missing) = 1")]
    [Arguments("LENGTH(s) NOT = 1")]
    [Arguments("LENGTH(s) =")]
    [Arguments("LENGTH(s) = NULL")]
    [Arguments("LENGTH(s) = 1.5")]
    [Arguments("LENGTH(s) = '1'")]
    [Arguments("LENGTH(s) = 9223372036854775808")]
    [Arguments("LENGTH(s) BETWEEN 1 AND")]
    [Arguments("LENGTH(s) BETWEEN NULL AND 2")]
    [Arguments("LENGTH(s) NOT BETWEEN 1 AND 2.5")]
    [Arguments("LENGTH(s) BETWEEN 1 AND 9223372036854775808")]
    [Arguments("INSTR(s) > 0")]
    [Arguments("INSTR(s,'a','b') > 0")]
    [Arguments("INSTR(s,1) > 0")]
    [Arguments("STRPOS(n,'a') > 0")]
    [Arguments("0 < INSTR(s,NULL)")]
    [Arguments("1.5 < LENGTH(s)")]
    [Arguments("NULL = LENGTH(s)")]
    [Arguments("9223372036854775808 > LENGTH(s)")]
    [Arguments("1 < LENGTH(n)")]
    [Arguments("1 < missing_function(s)")]
    [Arguments("LENGTH(s) + 1 > 2")]
    public async Task UnsupportedTextShapesReturnNull(string predicate)
    {
        var parsed = SqlVectorizedPredicate.Parse(predicate, Resolve, out _, textColumn: static slot => slot == TextSlot);
        await Assert.That(parsed).IsNull();
    }

    /// <summary>A missing ordinal-text slot policy prevents text function lowering.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TextPolicyRequired()
    {
        var parsed = SqlVectorizedPredicate.Parse("CONTAINS(s,'a')", Resolve, out _);
        await Assert.That(parsed).IsNull();
    }

    /// <summary>Resolves only fixture columns without evaluating any row values.</summary>
    /// <param name="name">Column identifier.</param>
    /// <returns>A fixture slot or an unknown-column sentinel.</returns>
    private static int Resolve(string name) => name switch
    {
        "s" => TextSlot,
        "n" => NumericSlot,
        _ => -1,
    };
}
