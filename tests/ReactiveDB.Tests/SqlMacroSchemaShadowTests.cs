// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Tests qualified macro resolution and temporary shadowing across schemas.</summary>
public sealed class SqlMacroSchemaShadowTests
{
    /// <summary>Unqualified scalar call.</summary>
    private const string ScalarCall = "SELECT m(2) AS v";

    /// <summary>Main-schema scalar call.</summary>
    private const string ScalarMain = "SELECT main.m(2) AS v";

    /// <summary>Temporary-schema scalar call.</summary>
    private const string ScalarTemp = "SELECT temp.m(2) AS v";

    /// <summary>Custom-schema scalar call.</summary>
    private const string ScalarCustom = "SELECT custom.m(2) AS v";

    /// <summary>Unqualified table call.</summary>
    private const string TableCall = "SELECT v FROM m(2)";

    /// <summary>Main-schema table call.</summary>
    private const string TableMain = "SELECT v FROM main.m(2)";

    /// <summary>Temporary-schema table call.</summary>
    private const string TableTemp = "SELECT v FROM temp.m(2)";

    /// <summary>Custom-schema table call.</summary>
    private const string TableCustom = "SELECT v FROM custom.m(2)";

    /// <summary>Expected temporary result.</summary>
    private const string TemporaryResult = "12";

    /// <summary>Expected custom schema result.</summary>
    private const string CustomResult = "102";

    /// <summary>Drop the temporary definition by name.</summary>
    private const string DropTemporary = "DROP MACRO temp.m";

    /// <summary>Drop the custom schema definition by name.</summary>
    private const string DropCustom = "DROP MACRO custom.m";

    /// <summary>Unqualified calls prefer temporary definitions and explicit drops affect only their selected schema.</summary>
    /// <param name="main">Main schema definition.</param>
    /// <param name="custom">Custom schema definition.</param>
    /// <param name="temporary">Temporary definition.</param>
    /// <param name="unqualifiedQuery">Unqualified invocation.</param>
    /// <param name="mainQuery">Main-schema invocation.</param>
    /// <param name="tempQuery">Temporary-schema invocation.</param>
    /// <param name="customQuery">Custom-schema invocation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CREATE MACRO main.m(x) AS x + 1", "CREATE MACRO custom.m(x) AS x + 100", "CREATE TEMP MACRO temp.m(x) AS x + 10", ScalarCall, ScalarMain, ScalarTemp, ScalarCustom)]
    [Arguments(
        "CREATE MACRO main.m(x) AS TABLE SELECT x + 1 AS v",
        "CREATE MACRO custom.m(x) AS TABLE SELECT x + 100 AS v",
        "CREATE TEMP MACRO temp.m(x) AS TABLE SELECT x + 10 AS v",
        TableCall,
        TableMain,
        TableTemp,
        TableCustom)]
    public async Task QualifiedCallsAndDropsRespectScope(
        string main,
        string custom,
        string temporary,
        string unqualifiedQuery,
        string mainQuery,
        string tempQuery,
        string customQuery)
    {
        var database = new Database();
        await SetupAsync(database, "CREATE SCHEMA custom");
        await SetupAsync(database, main);
        await SetupAsync(database, custom);
        await SetupAsync(database, temporary);
        await Assert.That(await ReadAsync(database.Current, unqualifiedQuery)).IsEqualTo(TemporaryResult);
        await Assert.That(await ReadAsync(database.Current, tempQuery)).IsEqualTo(TemporaryResult);
        await Assert.That(await ReadAsync(database.Current, mainQuery)).IsEqualTo("3");
        await Assert.That(await ReadAsync(database.Current, customQuery)).IsEqualTo(CustomResult);

        await SetupAsync(database, "DROP MACRO main.m");
        await Assert.That(await ReadAsync(database.Current, tempQuery)).IsEqualTo(TemporaryResult);
        await Assert.That(await ReadAsync(database.Current, customQuery)).IsEqualTo(CustomResult);
        await SetupAsync(database, DropTemporary);
        await Assert.That(await ReadAsync(database.Current, customQuery)).IsEqualTo(CustomResult);
        await SetupAsync(database, DropCustom);
        _ = await Assert.That(async () => await SetupAsync(database, DropCustom)).Throws<KeyNotFoundException>();
    }

    /// <summary>Dropping a temporary definition exposes the unqualified main definition again.</summary>
    /// <param name="main">Main schema definition.</param>
    /// <param name="temporary">Temporary definition.</param>
    /// <param name="query">Unqualified invocation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CREATE MACRO main.m(x) AS x + 1", "CREATE TEMP MACRO temp.m(x) AS x + 10", ScalarCall)]
    [Arguments("CREATE MACRO main.m(x) AS TABLE SELECT x + 1 AS v", "CREATE TEMP MACRO temp.m(x) AS TABLE SELECT x + 10 AS v", TableCall)]
    public async Task DroppingTemporaryRevealsMain(string main, string temporary, string query)
    {
        var database = new Database();
        await SetupAsync(database, main);
        await SetupAsync(database, temporary);
        await Assert.That(await ReadAsync(database.Current, query)).IsEqualTo(TemporaryResult);
        await SetupAsync(database, DropTemporary);
        await Assert.That(await ReadAsync(database.Current, query)).IsEqualTo("3");
    }

    /// <summary>Temporary declarations cannot target a permanent schema.</summary>
    /// <param name="sql">Invalid declaration.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("CREATE TEMP MACRO main.m(x) AS x")]
    [Arguments("CREATE TEMPORARY MACRO custom.m(x) AS x")]
    [Arguments("CREATE TEMP FUNCTION custom.m(x) AS TABLE SELECT x AS v")]
    public async Task TemporaryPermanentSchemaIsRejected(string sql)
    {
        var database = new Database();
        await SetupAsync(database, "CREATE SCHEMA custom");
        _ = await Assert.That(async () => await SetupAsync(database, sql)).Throws<FormatException>();
    }
}
