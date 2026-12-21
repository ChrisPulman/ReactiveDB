// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Checks schema-qualified table macro calls and their relation aliases.</summary>
public sealed class SqlMacroSchemaTableTests
{
    /// <summary>Two schemas expose distinguishable table macros with the same name.</summary>
    private const string Setup = "CREATE SCHEMA reporting; "
        + "CREATE MACRO main.windowed(lo, hi := 5) AS TABLE (SELECT i FROM range(10, 15) AS r(i) WHERE i > lo AND i < hi); "
        + "CREATE MACRO reporting.windowed(lo, hi := 5) AS TABLE (SELECT i FROM range(5) AS r(i) WHERE i > lo AND i < hi)";

    /// <summary>Qualified table calls accept defaults, positional and named arguments with implicit or explicit aliases.</summary>
    /// <param name="query">Table macro query.</param>
    /// <param name="expected">Expected first-column values.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT i FROM reporting.windowed(2) ORDER BY i", "3,4")]
    [Arguments("SELECT windowed.i FROM reporting.windowed(2) ORDER BY windowed.i", "3,4")]
    [Arguments("SELECT w.i FROM reporting.windowed(1, 4) AS w ORDER BY w.i", "2,3")]
    [Arguments("SELECT w.i FROM reporting.windowed(hi := 4, lo := 1) w ORDER BY w.i", "2,3")]
    [Arguments("SELECT w.i FROM reporting.windowed(1, hi => 3) AS w", "2")]
    [Arguments("SELECT w.i FROM REPORTING.windowed(lo := 3) AS w", "4")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task QualifiedCalls(string query, string expected) => ReadsAsync(Setup, query, expected);

    /// <summary>Macro sources bind independently in joins and retain their explicit aliases.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task QualifiedCallsInJoin() => ReadsAsync(
        Setup,
        "SELECT a.i FROM reporting.windowed(0, 4) AS a JOIN reporting.windowed(lo := 1, hi := 5) AS b ON a.i = b.i ORDER BY a.i",
        "2,3");

    /// <summary>The search path selects an unqualified macro while explicit qualification bypasses it.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task SearchPathAndExplicitSchema()
    {
        var database = new Database();
        await SetupAsync(database, $"{Setup}; SET search_path = 'reporting,main'");
        await Assert.That(await ReadAsync(database.Current, "SELECT i FROM windowed(2) ORDER BY i")).IsEqualTo("3,4");
        await Assert.That(await ReadAsync(database.Current, "SELECT i FROM main.windowed(10, 14) ORDER BY i")).IsEqualTo("11,12,13");
        _ = await database.ExecuteSqlAsync("SET search_path = 'main,reporting'", CancellationToken.None);
        await Assert.That(await ReadAsync(database.Current, "SELECT i FROM windowed(10, 14) ORDER BY i")).IsEqualTo("11,12,13");
        await Assert.That(await ReadAsync(database.Current, "SELECT i FROM reporting.windowed(2) ORDER BY i")).IsEqualTo("3,4");
    }
}
