// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Checks the lifetime of macros owned by dropped schemas.</summary>
public sealed class SqlMacroSchemaDropTests
{
    /// <summary>Default and explicit RESTRICT reject a schema containing only a macro without changing it.</summary>
    /// <param name="drop">Schema drop statement.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("DROP SCHEMA owned")]
    [Arguments("DROP SCHEMA owned RESTRICT")]
    public async Task RestrictPreservesMacro(string drop)
    {
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteBatchAsync("CREATE SCHEMA owned; CREATE MACRO owned.twice(x) AS x + x", token);
        await Assert.That(async () => await database.ExecuteSqlAsync(drop, token)).Throws<InvalidOperationException>();
        await Assert.That(await ReadAsync(database.Current, "SELECT owned.twice(3) AS v")).IsEqualTo("6");
        await Assert.That(await ReadAsync(database.Current, "SELECT schema_name FROM information_schema.schemata WHERE schema_name = 'owned'"))
            .IsEqualTo("owned");
    }

    /// <summary>CASCADE removes owned macros and relations while leaving other schemas intact, including after recreation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CascadeRemovesOnlyOwnedDefinitions()
    {
        var database = new Database();
        var token = CancellationToken.None;
        const string setup = "CREATE SCHEMA owned; CREATE SCHEMA kept; "
            + "CREATE MACRO owned.twice(x) AS x + x; CREATE MACRO owned.rows_after(n) AS TABLE SELECT i FROM range(3) r(i) WHERE i > n; "
            + "CREATE TABLE owned.items (i INTEGER); INSERT INTO owned.items VALUES (1); CREATE VIEW owned.v AS SELECT i FROM owned.items; "
            + "CREATE MACRO kept.twice(x) AS x + 10; CREATE TABLE kept.items (i INTEGER); INSERT INTO kept.items VALUES (7)";
        _ = await database.ExecuteBatchAsync(setup, token);
        _ = await database.ExecuteSqlAsync("DROP SCHEMA owned CASCADE", token);
        await Assert.That(await ReadAsync(database.Current, "SELECT kept.twice(3) AS v")).IsEqualTo("13");
        await Assert.That(await ReadAsync(database.Current, "SELECT i FROM kept.items")).IsEqualTo("7");
        await Assert.That(await ReadAsync(database.Current, "SELECT count(*) FROM information_schema.tables WHERE table_schema = 'owned'"))
            .IsEqualTo("0");

        _ = await database.ExecuteSqlAsync("CREATE SCHEMA owned", token);
        await Assert.That(async () => await database.ExecuteSqlAsync("DROP MACRO owned.twice", token)).Throws<KeyNotFoundException>();
        await Assert.That(async () => await database.ExecuteSqlAsync("DROP MACRO TABLE owned.rows_after", token)).Throws<KeyNotFoundException>();
        await Assert.That(await ReadAsync(database.Current, "SELECT count(*) FROM information_schema.tables WHERE table_schema = 'owned'"))
            .IsEqualTo("0");
        _ = await database.ExecuteSqlAsync("CREATE MACRO owned.twice(x) AS x + 1", token);
        await Assert.That(await ReadAsync(database.Current, "SELECT owned.twice(3) AS v")).IsEqualTo("4");
        await Assert.That(await ReadAsync(database.Current, "SELECT kept.twice(3) AS v")).IsEqualTo("13");
    }
}
