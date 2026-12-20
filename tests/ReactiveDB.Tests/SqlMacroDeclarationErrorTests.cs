// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies invalid SQL macro declarations are rejected when parsed.</summary>
public sealed class SqlMacroDeclarationErrorTests
{
    /// <summary>Overlapping arities, inconsistent kinds and malformed signatures cannot be stored.</summary>
    /// <param name="definition">Invalid macro definition.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CREATE MACRO m(a, b := 1) AS a, (a, b) AS b")]
    [Arguments("CREATE MACRO m(a, b) AS a, (a, b := 1, c := 2) AS b")]
    [Arguments("CREATE MACRO m() AS 1, (a := 1) AS a")]
    [Arguments("CREATE MACRO m(a) AS a, (a, b) AS TABLE (SELECT a)")]
    [Arguments("CREATE MACRO m(a) AS TABLE (SELECT a), (a, b) AS a")]
    [Arguments("CREATE MACRO m(a, A) AS a")]
    [Arguments("CREATE MACRO m(a := 1, b) AS b")]
    [Arguments("CREATE MACRO m(:= 1) AS 1")]
    [Arguments("CREATE MACRO m(a := ) AS a")]
    [Arguments("CREATE MACRO m(a, ) AS a")]
    [Arguments("CREATE MACRO m(a := (1 + 2) AS a")]
    [Arguments("CREATE MACRO m(a := [1, 2) AS a")]
    [Arguments("CREATE MACRO m(a := 'unterminated) AS a")]
    [Arguments("CREATE MACRO m(a) a")]
    [Arguments("CREATE MACRO m(a) AS")]
    [Arguments("CREATE MACRO m(a) AS a, (a, b)")]
    [Arguments("CREATE MACRO m(a) AS a, (a, b) AS")]
    public async Task RejectsMalformedDeclarations(string definition) =>
        _ = await Assert.That(() => SqlMacro.Parse(definition)).Throws<FormatException>();

    /// <summary>Direct recursion is rejected in every signature and its default expressions.</summary>
    /// <param name="definition">Recursive macro definition.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CREATE MACRO m(a := m()) AS a")]
    [Arguments("CREATE MACRO m(a := M(1)) AS a")]
    [Arguments("CREATE MACRO m(a) AS a, (a, b) AS m(a)")]
    [Arguments("CREATE MACRO m(a) AS a, (a, b, c := m(1)) AS b")]
    public async Task RejectsDirectRecursion(string definition) =>
        _ = await Assert.That(() => SqlMacro.Parse(definition)).Throws<FormatException>();
}
