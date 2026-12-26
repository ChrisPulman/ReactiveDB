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

    /// <summary>The caller column survives the entire comprehension.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CallerColumnSurvivesComprehension()
    {
        var database = new Database();
        await SetupAsync(database, "CREATE MACRO m(items, y) AS [x + y FOR x IN items]");
        await Assert.That(await SqlCriterionRows.ReadAsync(database.Current, "SELECT m([1,2], x) FROM (VALUES (10)) q(x)")).IsEqualTo("[11,12]");
    }

    /// <summary>References inserted under a local declaration retain their caller binding.</summary>
    /// <param name="definition">Macro setup.</param>
    /// <param name="expression">Caller expression.</param>
    /// <param name="expected">Projected result.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CREATE MACRO m(items,y) AS [x + y FOR x IN items]", "to_json(m([1,2], x))", "[11,12]")]
    [Arguments("CREATE MACRO m(items,y) AS [x + y FOR x IN items]", "to_json(m([1,2], q.x))", "[11,12]")]
    [Arguments("CREATE MACRO m(y) AS list_transform([2], lambda X: x + y)[1]", "m(x + 3)", "15")]
    [Arguments("CREATE MACRO m(y) AS list_transform([2], x -> x + y)[1]", "m(x)", "12")]
    [Arguments("CREATE MACRO m(y) AS [x + y FOR x IN [1,2] IF x < y][2]", "m(x)", "12")]
    [Arguments("CREATE MACRO m(y) AS [x + y FOR x IN [1]][1]; CREATE MACRO n(z) AS m(z + 1)", "n(x)", "12")]
    [Arguments("CREATE MACRO m(y) AS [x + y FOR x IN [1]][1]", "m(x + __macro_local_0)", "14")]
    [Arguments("CREATE MACRO m(y) AS [x + y FOR x IN [1]][1] + length('__macro_local_0')", "m(x)", "26")]
    [Arguments("CREATE MACRO m(y) AS (SELECT x + y FROM (VALUES (2)) t(x))", "m(x)", "12")]
    [Arguments("CREATE MACRO m(y) AS (SELECT x + y FROM (VALUES (2)) t(x))", "m(q.x)", "12")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CallerBindingsSurviveExpansion(string definition, string expression, string expected) =>
        ReadsAsync(definition, $"SELECT {expression} FROM (VALUES (10,3)) q(x,__macro_local_0)", expected);

    /// <summary>Nested scalar queries distinguish local columns from the outer table.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SubqueryCallerScope()
    {
        const string setup = "CREATE TABLE caller (x INTEGER); INSERT INTO caller VALUES (10); CREATE MACRO m(y) AS (SELECT x + y FROM (VALUES (2)) t(x))";
        await ReadsAsync(setup, "SELECT m(x) + abs(2) FROM caller", "14");
        await ReadsAsync(setup, "SELECT m(3)", "5");
        await ReadsAsync(setup, "SELECT abs(2) + m(x) FROM caller c", "14");
        await ReadsAsync(setup, "SELECT x FROM caller WHERE m(x) = 12", "10");
        await ReadsAsync("CREATE MACRO m(x,y) AS (SELECT x + y FROM (VALUES (2)) t(x)) + x", "SELECT m(3,x) FROM (VALUES (10)) q(x)", "15");
        await ReadsAsync("CREATE MACRO m(y) AS (SELECT y + 1)", "SELECT m(2)", "3");
    }

    /// <summary>VALUES does not introduce a SELECT owner for a scalar subquery.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StandaloneValuesHasNoCallerRelation()
    {
        var macro = SqlMacro.Parse("CREATE MACRO m(y) AS (SELECT y + 1)");
        var macros = SqlDefinitions.Empty.Macros.Add(macro.Name, macro);
        await Assert.That(SqlMacroExpander.Expand("VALUES (m(3))", macros)).IsEqualTo("VALUES (((SELECT (3) + 1)))");
    }

    /// <summary>Local names cannot supply a missing argument column.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task RejectsMissingCallerColumn() =>
        RejectsAsync("CREATE MACRO m(y) AS [x + y FOR x IN [1]]", "SELECT m(x) FROM (VALUES (10)) q(z)", typeof(ArgumentException));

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
