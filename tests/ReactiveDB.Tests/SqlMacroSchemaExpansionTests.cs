// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Checks expansion of schema-qualified scalar macros.</summary>
public sealed class SqlMacroSchemaExpansionTests
{
    /// <summary>Definitions for a qualified typed macro with disjoint overloads.</summary>
    private const string TypedSetup = "CREATE SCHEMA alpha; CREATE MACRO alpha.mixed(x INTEGER, y BIGINT := '1') AS x + y, (a, b, c) AS a * b * c";

    /// <summary>Literal text resembling a qualified call.</summary>
    private const string Literal = "alpha.identity(7)";

    /// <summary>Calls in arguments and bodies resolve the schema of each qualified name.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NestedQualifiedCalls()
    {
        const string setup = "CREATE SCHEMA alpha; CREATE SCHEMA beta; CREATE MACRO beta.step(x) AS x + 1; "
            + "CREATE MACRO alpha.step(x) AS beta.step(x) * 2";
        var database = new Database();
        await SetupAsync(database, setup);
        await Assert.That(await ReadAsync(database.Current, "SELECT alpha.step(beta.step(3))")).IsEqualTo("10");
        await Assert.That(await ReadAsync(database.Current, "SELECT beta.step(alpha.step(3))")).IsEqualTo("9");
    }

    /// <summary>Cross-schema cycles fail while an acyclic pair with matching local names remains valid.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CrossSchemaRecursionIsRejected()
    {
        const string setup = "CREATE SCHEMA alpha; CREATE SCHEMA beta; CREATE MACRO alpha.first(x) AS beta.second(x); "
            + "CREATE MACRO beta.second(x) AS alpha.first(x)";
        await RejectsAsync(setup, "SELECT alpha.first(1)", typeof(FormatException));
    }

    /// <summary>Qualified calls bind typed arguments, defaults, named values, and overloads.</summary>
    /// <param name="query">Qualified macro call.</param>
    /// <param name="expected">Expected first column.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT alpha.mixed('4')", "5")]
    [Arguments("SELECT alpha.mixed(y := '7', x := '4')", "11")]
    [Arguments("SELECT alpha.mixed(2, 3, 4)", "24")]
    [Arguments("SELECT typeof(alpha.mixed('4'))", "BIGINT")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TypedDefaultsAndOverloads(string query, string expected) => ReadsAsync(TypedSetup, query, expected);

    /// <summary>Macro-like text inside SQL string literals is not expanded.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LiteralTextIsUntouched()
    {
        const string setup = "CREATE SCHEMA alpha; CREATE MACRO alpha.identity(x) AS x";
        var database = new Database();
        await SetupAsync(database, setup);
        await Assert.That(await ReadAsync(database.Current, "SELECT alpha.identity('alpha.identity(7)')"))
            .IsEqualTo(Literal);
        await Assert.That(await ReadAsync(database.Current, "SELECT 'alpha.identity(7)'")).IsEqualTo(Literal);
    }

    /// <summary>Encoded catalog names cannot bypass qualification.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RejectsInternalNames()
    {
        var macros = SqlDefinitions.Empty.Macros.Add(SqlSchemaNames.Key("sales", "m"), SqlMacro.Parse("CREATE MACRO sales.m() AS 1"));
        await Assert.That(() => SqlMacroExpander.Expand("SELECT sales⁀m()", macros)).Throws<FormatException>();
    }

    /// <summary>Direct recursion follows the owning schema while distinct functions may share a schema name.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task QualifiedRecursionFollowsOwner()
    {
        await Assert.That(static () => SqlMacro.Parse("CREATE MACRO sales.m(x) AS sales.m(x)")).Throws<FormatException>();
        await Assert.That(static () => SqlMacro.Parse("CREATE MACRO sales.m(x := sales.m(1)) AS x")).Throws<FormatException>();
        await ReadsAsync("CREATE SCHEMA sales; CREATE MACRO sales.inc(x) AS x+1; CREATE MACRO sales(x) AS sales.inc(x)", "SELECT sales(2)", "3");
    }

    /// <summary>An unsupported three-part name is not partially replaced as a qualified or unqualified call.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ThreePartNameIsNotPartiallyExpanded()
    {
        const string sql = "SELECT catalog.alpha.identity(7), 'alpha.identity(7)'";
        var macro = SqlMacro.Parse("CREATE MACRO identity(x) AS x");
        var macros = ImmutableDictionary<string, SqlMacro>.Empty.Add(SqlSchemaNames.Key("alpha", "identity"), macro).Add("identity", macro);
        await Assert.That(SqlMacroExpander.Expand(sql, macros)).IsEqualTo(sql);
        const string temporary = "SELECT temp.identity(7)";
        await Assert.That(SqlMacroExpander.Expand(temporary, macros)).IsEqualTo(temporary);
    }
}
