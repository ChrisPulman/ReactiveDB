// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Checks scalar macro resolution and creation with a schema search path.</summary>
public sealed class SqlMacroSchemaPathTests
{
    /// <summary>Three schemas with independently defined macros of the same name.</summary>
    private const string Definitions = "CREATE SCHEMA alpha; CREATE SCHEMA beta; "
        + "CREATE MACRO marker(x) AS x + 1; CREATE MACRO alpha.marker(x) AS x + 10; "
        + "CREATE MACRO beta.marker(x) AS x + 100; CREATE MACRO beta.only_beta(x) AS x + 20; "
        + "CREATE MACRO only_main(x) AS x + 30";

    /// <summary>The first matching schema wins; qualified calls ignore path order.</summary>
    /// <param name="path">Search path setting.</param>
    /// <param name="query">Scalar macro invocation.</param>
    /// <param name="expected">Expected value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("alpha,beta,main", "SELECT marker(1)", "11")]
    [Arguments("beta,alpha,main", "SELECT marker(1)", "101")]
    [Arguments("main,alpha,beta", "SELECT marker(1)", "2")]
    [Arguments("alpha,beta,main", "SELECT only_beta(1)", "21")]
    [Arguments("alpha,beta,main", "SELECT only_main(1)", "31")]
    [Arguments("alpha,beta,main", "SELECT beta.marker(1)", "101")]
    [Arguments("beta,alpha,main", "SELECT main.marker(1)", "2")]
    [Arguments("  BeTa , AlPhA , MAIN  ", "SELECT MaRkEr (1)", "101")]
    [Arguments("beta,alpha,main", "SELECT ALPHA . MaRkEr (1)", "11")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task Lookup(string path, string query, string expected) =>
        ReadsAsync($"{Definitions}; SET search_path = '{path}'", query, expected);

    /// <summary>An unqualified definition is created in the first schema of the current path.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CreateInFirstSchema()
    {
        var db = new Database();
        _ = await db.ExecuteBatchAsync(
            "CREATE SCHEMA alpha; CREATE SCHEMA beta; SET search_path = 'beta,alpha,main'; "
            + "CREATE MACRO created(x) AS x + 7; SET search_path = 'alpha,main'", CancellationToken.None);
        await Assert.That(await ReadAsync(db.Current, "SELECT beta.created(1)")).IsEqualTo("8");
        _ = await db.ExecuteSqlAsync("SET search_path = 'beta,alpha,main'", CancellationToken.None);
        await Assert.That(await ReadAsync(db.Current, "SELECT created(1)")).IsEqualTo("8");
    }

    /// <summary>Reset restores lookup and default creation to the main schema.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ResetRestoresMain()
    {
        var db = new Database();
        _ = await db.ExecuteBatchAsync($"{Definitions}; SET search_path = 'alpha,beta,main'", CancellationToken.None);
        await Assert.That(await ReadAsync(db.Current, "SELECT marker(1)")).IsEqualTo("11");
        _ = await db.ExecuteBatchAsync("RESET search_path; CREATE MACRO after_reset(x) AS x + 40", CancellationToken.None);
        await Assert.That(await ReadAsync(db.Current, "SELECT marker(1)")).IsEqualTo("2");
        await Assert.That(await ReadAsync(db.Current, "SELECT main.after_reset(1)")).IsEqualTo("41");
    }
}
