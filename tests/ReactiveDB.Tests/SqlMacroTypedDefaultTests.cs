// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Verifies typed scalar macro arguments and defaults.</summary>
public sealed class SqlMacroTypedDefaultTests
{
    /// <summary>Mixes typed and untyped parameters with disjoint arity overloads.</summary>
    private const string Definition = "CREATE MACRO mixed(x INTEGER, y BIGINT := '1', z := 'tail') AS concat(typeof(x), ':', typeof(y), ':', typeof(z)), (a, b, c, d) AS a + b + c + d";

    /// <summary>Typed arguments use SQL cast semantics and untyped arguments retain their type.</summary>
    /// <param name="query">Macro invocation.</param>
    /// <param name="expected">Expected first column.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT mixed('4')", "INTEGER:BIGINT:VARCHAR")]
    [Arguments("SELECT mixed('4', '7')", "INTEGER:BIGINT:VARCHAR")]
    [Arguments("SELECT mixed('4', '7', 9)", "INTEGER:BIGINT:INTEGER")]
    [Arguments("SELECT mixed(z := 9, x := '4')", "INTEGER:BIGINT:INTEGER")]
    [Arguments("SELECT mixed('4', z => 9, y => '7')", "INTEGER:BIGINT:INTEGER")]
    [Arguments("SELECT mixed(1, 2, 3, 4)", "10")]
    [Arguments("SELECT mixed(d := 4, b := 2, a := 1, c := 3)", "10")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task BindsTypedDefaultsAndOverloads(string query, string expected) => ReadsAsync(Definition, query, expected);

    /// <summary>Typed values and defaults are converted before evaluating the body.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ConvertsValues() => ReadsAsync(
        "CREATE MACRO add_values(x INTEGER, y BIGINT := '1', z := 2) AS x + y + z",
        "SELECT add_values('4')",
        "7");

    /// <summary>Type dimensions may precede an assigned decimal default.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DecimalDefaultsKeepTypeDimensions()
    {
        const string definition = "CREATE MACRO price(x DECIMAL(8,2) := '12.34') AS x";
        var db = new Database();
        await SetupAsync(db, definition);
        await Assert.That(await ReadAsync(db.Current, "SELECT price()")).IsEqualTo(await ReadAsync(db.Current, "SELECT CAST('12.34' AS DECIMAL(8,2))"));
        await Assert.That(SqlMacro.Parse(definition).Definition).IsEqualTo(definition);
        await Assert.That(SqlMacro.Parse("CREATE MACRO label(x VARCHAR => ':=') AS x").Definition)
            .IsEqualTo("CREATE MACRO label(x VARCHAR := ':=') AS x");
    }

    /// <summary>Canonical typed declarations can be parsed again without changing their definition.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TypedDefinitionRoundTrips()
    {
        var normalized = SqlMacro.Parse(Definition).Definition;
        await Assert.That(normalized).IsEqualTo(Definition);
        await Assert.That(SqlMacro.Parse(normalized).Definition).IsEqualTo(normalized);
        await ReadsAsync(normalized, "SELECT mixed(x := '4')", "INTEGER:BIGINT:VARCHAR");
    }
}
