// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Verifies macro parameters respect list comprehension scopes.</summary>
public sealed class SqlMacroComprehensionTests
{
    /// <summary>Argument substituted for the first macro parameter.</summary>
    private const string FirstArgument = "arg_x";

    /// <summary>Argument substituted for the second macro parameter.</summary>
    private const string SecondArgument = "arg_y";

    /// <summary>Local element and index names shadow parameters only in their scopes.</summary>
    /// <param name="definition">Macro definition.</param>
    /// <param name="expected">Expected substituted body.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CREATE MACRO m(x, y) AS [x + y FOR x IN x IF x > y] + x", "([x + (arg_y) FOR x IN (arg_x) IF x > (arg_y)] + (arg_x))")]
    [Arguments("CREATE MACRO m(x, y) AS [x + y FOR x,y IN y IF y > 0] + y", "([x + y FOR x,y IN (arg_y) IF y > 0] + (arg_y))")]
    [Arguments("CREATE MACRO m(x, y) AS [X FOR x IN y IF X > 0] + x", "([X FOR x IN (arg_y) IF X > 0] + (arg_x))")]
    [Arguments("CREATE MACRO m(x, y) AS [x FOR x IN [1]] || [x FOR y IN [x]]", "([x FOR x IN [1]] || [(arg_x) FOR y IN [(arg_x)]])")]
    [Arguments("CREATE MACRO m(x, y) AS [[x FOR x IN [x]] FOR x IN y IF x > 0] + x", "([[x FOR x IN [x]] FOR x IN (arg_y) IF x > 0] + (arg_x))")]
    public async Task SubstitutionRespectsScopes(string definition, string expected)
    {
        var macro = SqlMacro.Parse(definition);
        var actual = macro.Signatures[0].Substitute([FirstArgument, SecondArgument]);
        await Assert.That(actual).IsEqualTo(expected);
    }

    /// <summary>Comprehension scopes survive macro expansion and SQL binding.</summary>
    /// <param name="definition">Macro definition.</param>
    /// <param name="query">Query invoking the macro.</param>
    /// <param name="expected">Expected first column value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CREATE MACRO select_items(x, y) AS [x + y FOR x IN x IF x > y][1]", "SELECT select_items([1,2,3], 1)", "3")]
    [Arguments("CREATE MACRO select_index(x, i) AS [x + i FOR x,i IN [10,20] IF i > 1][1] + i", "SELECT select_index(99, 5)", "27")]
    [Arguments("CREATE MACRO sibling(x) AS [x FOR x IN [1]][1] + x", "SELECT sibling(7)", "8")]
    [Arguments("CREATE MACRO nested_items(x) AS [[x FOR x IN [x]] FOR x IN [1,2]][2][1] + x", "SELECT nested_items(7)", "9")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ExecutesWithScopedBindings(string definition, string query, string expected) => ReadsAsync(definition, query, expected);

    /// <summary>Only complete local declarations can bind a candidate during token analysis.</summary>
    /// <param name="body">Token stream to inspect before SQL binding.</param>
    /// <param name="expected">Whether the projection uses a local name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("[x FOR x IN items", false)]
    [Arguments("[x FOR x y z IN items]", false)]
    [Arguments("[x FOR x,y,z IN items]", false)]
    [Arguments("[x FOR 1 IN items]", false)]
    [Arguments("[x FOR 'x' IN items]", false)]
    [Arguments("[x FOR \"X\" IN items]", true)]
    [Arguments("[x FOR y,z IN items]", false)]
    [Arguments("[x FOR y,x IN items]", true)]
    public async Task ChecksBindingShape(string body, bool expected) =>
        await Assert.That(SqlMacroComprehensionScope.Shadows(body, SqlTokens.Tokenize(body), 1, "x")).IsEqualTo(expected);

    /// <summary>The FOR marker is not a local reference.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ClauseMarkerIsOutsideScope()
    {
        const string body = "[x FOR x IN items]";
        const int marker = 2;
        await Assert.That(SqlMacroComprehensionScope.Shadows(body, SqlTokens.Tokenize(body), marker, "x")).IsFalse();
    }
}
