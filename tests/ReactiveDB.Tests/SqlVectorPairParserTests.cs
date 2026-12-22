// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks parsing of column-to-column vector predicates.</summary>
public sealed class SqlVectorPairParserTests
{
    /// <summary>Slot of the first integer column.</summary>
    private const int FirstIntegerSlot = 0;

    /// <summary>Slot of the second integer column.</summary>
    private const int SecondIntegerSlot = 1;

    /// <summary>Slot of the DOUBLE column.</summary>
    private const int DoubleSlot = 2;

    /// <summary>Slot of the text column.</summary>
    private const int TextSlot = 3;

    /// <summary>Supported column comparisons produce a vector predicate.</summary>
    /// <param name="text">Predicate text.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("a > b")]
    [Arguments("a IS DISTINCT FROM b")]
    [Arguments("NOT (a > b)")]
    [Arguments("a BETWEEN b AND a")]
    public async Task SupportedPairs(string text) =>
        await Assert.That(Parse(text)).IsNotNull();

    /// <summary>Unsupported or malformed column comparisons fall back.</summary>
    /// <param name="text">Predicate text.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("s > a")]
    [Arguments("d > s")]
    [Arguments("unknown > a")]
    [Arguments("a > unknown")]
    [Arguments("a > b extra")]
    [Arguments("a >")]
    [Arguments("a IS DISTINCT b")]
    [Arguments("a BETWEEN b AND")]
    public async Task UnsupportedPairs(string text) =>
        await Assert.That(Parse(text)).IsNull();

    /// <summary>Reserved constants cannot be bound as unquoted threshold columns.</summary>
    /// <param name="text">Comparison with a literal keyword.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("a = NuLl")]
    [Arguments("a = true")]
    [Arguments("a = FALSE")]
    public async Task LiteralKeywords(string text) =>
        await Assert.That(SqlVectorizedPredicate.Parse(text, static _ => FirstIntegerSlot, out _)).IsNull();

    /// <summary>Integer-only schemas can use identifiers beginning with an underscore.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task IntegerSchema() =>
        await Assert.That(SqlVectorizedPredicate.Parse("a > _limit", static _ => FirstIntegerSlot, out _)).IsNotNull();

    /// <summary>Parses using the test column schema.</summary>
    /// <param name="text">Predicate text.</param>
    /// <returns>The parsed predicate, or null.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static SqlVectorizedPredicate? Parse(string text) =>
        SqlVectorizedPredicate.Parse(text, Resolve, out _, static slot => slot == DoubleSlot, static slot => slot == TextSlot);

    /// <summary>Resolves the test columns to their slots.</summary>
    /// <param name="name">Column name.</param>
    /// <returns>The slot, or -1 when unknown.</returns>
    private static int Resolve(string name) => name switch
    {
        "a" => FirstIntegerSlot,
        "b" => SecondIntegerSlot,
        "d" => DoubleSlot,
        "s" => TextSlot,
        _ => -1,
    };
}
