// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Verifies macro substitution respects list lambda parameter scopes.</summary>
public sealed class SqlMacroLambdaTests
{
    /// <summary>Macro containing a keyword lambda and a sibling reference.</summary>
    private const string KeywordMacro = "CREATE MACRO apply_values(x, y) AS list_extract(list_transform([1,2], lambda x: x + y), 2) + x";

    /// <summary>Expansion of the keyword lambda macro.</summary>
    private const string KeywordExpansion = "(list_extract(list_transform([1,2], lambda x: x + (5)), 2) + (10))";

    /// <summary>Macro with a single arrow parameter matching case-insensitively.</summary>
    private const string SingleArrowMacro = "CREATE MACRO single_value(x) AS list_extract(list_transform([1], X -> X + 1), 1) + x";

    /// <summary>Expansion of the single-parameter arrow macro.</summary>
    private const string SingleArrowExpansion = "(list_extract(list_transform([1], X -> X + 1), 1) + (10))";

    /// <summary>Macro containing a multi-parameter arrow lambda.</summary>
    private const string ArrowMacro = "CREATE MACRO reduce_values(x, y) AS list_reduce([1,2], (x, y) -> x + y) + x + y";

    /// <summary>Expansion of the arrow lambda macro.</summary>
    private const string ArrowExpansion = "(list_reduce([1,2], (x, y) -> x + y) + (10) + (5))";

    /// <summary>Macro containing nested lambdas and an unshadowed capture.</summary>
    private const string NestedMacro = "CREATE MACRO nested_values(x, y, z) AS list_extract(list_transform([1], lambda x: list_extract(list_transform([2], lambda y: x + y + z), 1)), 1) + x + y";

    /// <summary>Expansion of the nested lambda macro.</summary>
    private const string NestedExpansion = "(list_extract(list_transform([1], lambda x: list_extract(list_transform([2], lambda y: x + y + (3)), 1)), 1) + (10) + (20))";

    /// <summary>Parsed signatures preserve shadowed declarations and uses while substituting free references.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SubstitutionRespectsLambdaScopes()
    {
        var keyword = SqlMacro.Parse(KeywordMacro);
        var singleArrow = SqlMacro.Parse(SingleArrowMacro);
        var arrow = SqlMacro.Parse(ArrowMacro);
        var nested = SqlMacro.Parse(NestedMacro);

        await Assert.That(keyword.Signatures[0].Substitute(["10", "5"])).IsEqualTo(KeywordExpansion);
        await Assert.That(singleArrow.Signatures[0].Substitute(["10"])).IsEqualTo(SingleArrowExpansion);
        await Assert.That(arrow.Signatures[0].Substitute(["10", "5"])).IsEqualTo(ArrowExpansion);
        await Assert.That(nested.Signatures[0].Substitute(["10", "20", "3"])).IsEqualTo(NestedExpansion);
    }

    /// <summary>Keyword lambdas capture unshadowed macro arguments and leave sibling references available.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task KeywordLambdaEvaluates() => ReadsAsync(KeywordMacro, "SELECT apply_values(10, 5)", "17");

    /// <summary>Single arrow parameters shadow matching macro arguments regardless of case.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SingleArrowLambdaEvaluates() => ReadsAsync(SingleArrowMacro, "SELECT single_value(10)", "12");

    /// <summary>Arrow lambda parameters shadow both macro arguments only inside their body.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ArrowLambdaEvaluates() => ReadsAsync(ArrowMacro, "SELECT reduce_values(10, 5)", "18");

    /// <summary>Nested lambdas capture enclosing lambda parameters and free macro arguments.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task NestedLambdasEvaluate() => ReadsAsync(NestedMacro, "SELECT nested_values(10, 20, 3)", "36");

    /// <summary>The input expression and reduction seed are outside the lambda scope.</summary>
    /// <param name="body">Input SQL text.</param>
    /// <param name="expected">Expanded SQL body.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("list_transform(x, x -> x)", "(list_transform((items), x -> x))")]
    [Arguments("list_transform(x)", "(list_transform((items)))")]
    [Arguments("list_reduce([1,2], (x, y) -> x + y, x)", "(list_reduce([1,2], (x, y) -> x + y, (items)))")]
    [Arguments("columns(x -> x)", "(columns(x -> x))")]
    public async Task SubstitutesOutsideLambda(string body, string expected)
    {
        var signature = new SqlMacroSignature(["x"], [], false, body);
        await Assert.That(signature.Substitute(["items"])).IsEqualTo(expected);
    }
}
