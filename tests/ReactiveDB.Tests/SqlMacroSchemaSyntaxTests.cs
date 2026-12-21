// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks schema-qualified macro statement recognition and stored definitions.</summary>
public sealed class SqlMacroSchemaSyntaxTests
{
    /// <summary>Creation and removal capture the optional qualifier independently of the name.</summary>
    /// <param name="sql">Statement text.</param>
    /// <param name="schema">Expected schema capture.</param>
    /// <param name="name">Expected name capture.</param>
    /// <param name="creation">Whether the statement creates a macro.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CREATE MACRO m(x) AS x", "", "m", true)]
    [Arguments("  create or replace function Sales . m(x) AS x; ", "Sales", "m", true)]
    [Arguments("CREATE TEMPORARY MACRO IF NOT EXISTS temp.m() AS 1", "temp", "m", true)]
    [Arguments("CREATE MACRO \"Sales\".\"m\"() AS 1", "Sales", "m", true)]
    [Arguments("DROP MACRO \"Sales\".\"m\"", "Sales", "m", false)]
    [Arguments("DROP MACRO m", "", "m", false)]
    [Arguments("drop function if exists Sales . m;", "Sales", "m", false)]
    [Arguments("DROP TEMP FUNCTION TABLE IF EXISTS temp.m", "temp", "m", false)]
    public async Task MatchesNamesAndQualifiers(string sql, string schema, string name, bool creation)
    {
        var match = SqlMacro.Match(sql);
        await Assert.That(match).IsNotNull();
        await Assert.That(match!.Groups[nameof(schema)].Value).IsEqualTo(schema);
        await Assert.That(match.Groups[nameof(name)].Value).IsEqualTo(name);
        await Assert.That(match.Groups["body"].Success).IsEqualTo(creation);
    }

    /// <summary>Definitions normalize qualifiers and preserve the legacy main schema form.</summary>
    /// <param name="sql">Creation text.</param>
    /// <param name="definition">Expected stored definition.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CREATE MACRO m(x) AS x + 1", "CREATE MACRO m(x) AS x + 1")]
    [Arguments("CREATE FUNCTION MAIN . m( x ) AS x + 1;", "CREATE MACRO m(x) AS x + 1")]
    [Arguments("CREATE OR REPLACE MACRO Sales . m( x ) AS x + 1;", "CREATE MACRO Sales.m(x) AS x + 1")]
    [Arguments("CREATE MACRO temp.m(x) AS x", "CREATE MACRO m(x) AS x")]
    public async Task ParsesNormalizedDefinition(string sql, string definition)
    {
        var macro = SqlMacro.Parse(sql);
        await Assert.That(macro.Name).IsEqualTo("m");
        await Assert.That(macro.Definition).IsEqualTo(definition);
        await Assert.That(SqlMacro.Parse(macro.Definition).Definition).IsEqualTo(definition);
    }

    /// <summary>Resolved schemas override the qualifier while main and temporary scopes remain unqualified.</summary>
    /// <param name="schema">Resolved schema.</param>
    /// <param name="definition">Expected stored definition.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("other", "CREATE MACRO other.m(x) AS x")]
    [Arguments("MAIN", "CREATE MACRO m(x) AS x")]
    [Arguments("temp", "CREATE MACRO m(x) AS x")]
    [Arguments("", "CREATE MACRO m(x) AS x")]
    public async Task ResolvedSchemaControlsDefinition(string schema, string definition)
    {
        var match = SqlMacro.Match("CREATE MACRO Sales.m(x) AS x")!;
        await Assert.That(SqlMacro.Create(match, schema).Definition).IsEqualTo(definition);
    }

    /// <summary>Reserved catalog separators cannot appear in either SQL identifier.</summary>
    /// <param name="sql">Statement containing the separator.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CREATE MACRO a⁀b.m() AS 1")]
    [Arguments("CREATE MACRO a.m⁀n() AS 1")]
    [Arguments("DROP MACRO a⁀b.m")]
    [Arguments("DROP FUNCTION a.m⁀n")]
    public async Task RejectsReservedSeparator(string sql) =>
        await Assert.That(() => SqlMacro.Match(sql)).Throws<FormatException>();

    /// <summary>A resolved schema cannot smuggle the reserved separator into a stored definition.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsReservedSeparatorInResolvedSchema()
    {
        var match = SqlMacro.Match("CREATE MACRO m() AS 1")!;
        await Assert.That(() => SqlMacro.Create(match, "a⁀b")).Throws<FormatException>();
    }

    /// <summary>Statements outside the macro grammar do not match qualified macro syntax.</summary>
    /// <param name="sql">Candidate statement.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT m(1)")]
    [Arguments("CREATE TABLE a.m (x INTEGER)")]
    [Arguments("CREATE MACRO a.b.m() AS 1")]
    [Arguments("DROP MACRO a..m")]
    public async Task NonMacroStatementsDoNotMatch(string sql) =>
        await Assert.That(SqlMacro.Match(sql)).IsNull();

    /// <summary>Stored definitions must be persistent creation statements.</summary>
    /// <param name="sql">Invalid stored definition.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("DROP MACRO sales.m")]
    [Arguments("CREATE TEMP MACRO sales.m() AS 1")]
    public async Task RejectsNonPersistentDefinitions(string sql) =>
        await Assert.That(() => SqlMacro.Parse(sql)).Throws<FormatException>();
}
