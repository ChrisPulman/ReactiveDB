// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB.Tests;

/// <summary>Verifies nested SQL literal values survive macro argument binding.</summary>
public sealed class SqlMacroNestedValueTests
{
    /// <summary>Nested literals bind as one actual argument, preserving their text.</summary>
    /// <param name="value">SQL expression passed to the macro.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("[1, 2, 3]")]
    [Arguments("[[1, 2], [3, 4]]")]
    [Arguments("{'outer': {'a': 1, 'b': 2}, 'items': [3, 4]}")]
    [Arguments("['a,b', 'it''s', '])}', ':=', '=>']")]
    [Arguments("{'text': 'a,b])}', 'items': ['x,y', 'q''q']}")]
    public async Task PositionalActualPreservesNestedValue(string value)
    {
        var macro = new SqlMacro("nested_value", [new SqlMacroSignature(["x", "y"], [], false, "x + y")], string.Empty);
        var macros = ImmutableDictionary<string, SqlMacro>.Empty.Add(macro.Name, macro);
        var actual = SqlMacroExpander.Expand($"SELECT nested_value({value}, 17)", macros);
        await Assert.That(actual).IsEqualTo($"SELECT (({value}) + (17))");
    }

    /// <summary>Defaults and named actuals retain nested delimiters and quoted punctuation.</summary>
    /// <param name="value">Default SQL expression.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("[1, 2, 3]")]
    [Arguments("{'outer': {'a': 1, 'b': 2}, 'items': [3, 4]}")]
    [Arguments("['a,b', 'it''s', '])}', ':=', '=>']")]
    public async Task DefaultAndNamedActualPreserveNestedValue(string value)
    {
        var macro = new SqlMacro("nested_value", [new SqlMacroSignature(["x", "y"], [value], false, "x + y")], string.Empty);
        var macros = ImmutableDictionary<string, SqlMacro>.Empty.Add(macro.Name, macro);
        var expected = $"SELECT ((17) + ({value}))";
        await Assert.That(SqlMacroExpander.Expand("SELECT nested_value(17)", macros)).IsEqualTo(expected);
        await Assert.That(SqlMacroExpander.Expand($"SELECT nested_value(y := {value}, x := 17)", macros)).IsEqualTo(expected);
        await Assert.That(SqlMacroExpander.Expand($"SELECT nested_value(17, y => {value})", macros)).IsEqualTo(expected);
    }
}
