// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks catalog context after selecting attached databases and schemas.</summary>
public sealed class SqlCatalogUseContextTests
{
    /// <summary>Attached catalog alias.</summary>
    private const string Scratch = "scratch";

    /// <summary>Primary catalog name.</summary>
    private const string Primary = "reactivedb";

    /// <summary>Default schema name.</summary>
    private const string Main = "main";

    /// <summary>Attached named schema.</summary>
    private const string Reporting = "reporting";

    /// <summary>Context-like result alias.</summary>
    private const string CatalogColumn = "current_catalog";

    /// <summary>Database, catalog and search-path functions follow USE and reset to the primary catalog.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UseChangesCatalogAndSchemaContext()
    {
        await using var connection = new DatabaseConnection(new Database());
        _ = await connection.ExecuteSqlAsync("ATTACH ':memory:' AS scratch", CancellationToken.None);
        _ = await connection.ExecuteSqlAsync("CREATE SCHEMA scratch.reporting", CancellationToken.None);
        _ = await connection.ExecuteSqlAsync("USE SCRATCH", CancellationToken.None);
        await CheckContextAsync(connection, Scratch, Main, false);
        var path = await connection.QuerySql("SELECT in_search_path('scratch', 'main') AS present", CancellationToken.None).SingleAsync();
        await Assert.That(path["present"] is true).IsTrue();
        _ = await connection.ExecuteSqlAsync("USE ScRaTcH.RePoRtInG", CancellationToken.None);
        await CheckContextAsync(connection, Scratch, Reporting, false);
        _ = await connection.ExecuteSqlAsync("USE reactivedb", CancellationToken.None);
        await CheckContextAsync(connection, Primary, Main, true);
    }

    /// <summary>Context binding preserves strings, quoted identifiers and explicit aliases.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task StringsIdentifiersAndAliasesRemainLiteral()
    {
        await using var connection = new DatabaseConnection(new Database());
        _ = await connection.ExecuteSqlAsync("ATTACH ':memory:' AS scratch", CancellationToken.None);
        _ = await connection.ExecuteSqlAsync("USE SCRATCH", CancellationToken.None);
        const string sql = "SELECT 'current_database()' AS current_schema, 'current_catalog' AS current_catalog";
        var row = await connection.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["current_schema"]).IsEqualTo("current_database()");
        await Assert.That(row[CatalogColumn]).IsEqualTo(CatalogColumn);

        const string quoted = "SELECT \"current_catalog\" FROM (SELECT 'column value' AS \"current_catalog\") t";
        var result = await connection.QuerySql(quoted, CancellationToken.None).SingleAsync();
        await Assert.That(result[CatalogColumn]).IsEqualTo("column value");
        var aliases = await connection.QuerySql("SELECT current_catalog() AS current_schema, current_schema() AS current_catalog", CancellationToken.None).SingleAsync();
        await Assert.That(string.Equals((string?)aliases["current_schema"], Scratch, StringComparison.OrdinalIgnoreCase)).IsTrue();
        await Assert.That(string.Equals((string?)aliases[CatalogColumn], Main, StringComparison.OrdinalIgnoreCase)).IsTrue();
    }

    /// <summary>Reads the context spellings and checks path membership.</summary>
    /// <param name="connection">Active connection.</param>
    /// <param name="catalog">Expected catalog.</param>
    /// <param name="schema">Expected active schema.</param>
    /// <param name="primaryVisible">Whether the primary catalog belongs to the active search path.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckContextAsync(DatabaseConnection connection, string catalog, string schema, bool primaryVisible)
    {
        const string sql = "SELECT current_database() AS d, current_catalog AS c, current_catalog() AS f, current_schema() AS s, "
            + "current_schemas(true) AS p, current_schemas(false) AS q, in_search_path(current_database(), current_schema()) AS active, "
            + "in_search_path('REACTIVEDB', current_schema()) AS primary_visible";
        var row = await connection.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(string.Equals((string?)row["d"], catalog, StringComparison.OrdinalIgnoreCase)).IsTrue();
        await Assert.That(string.Equals((string?)row["c"], catalog, StringComparison.OrdinalIgnoreCase)).IsTrue();
        await Assert.That(string.Equals((string?)row["f"], catalog, StringComparison.OrdinalIgnoreCase)).IsTrue();
        await Assert.That(string.Equals((string?)row["s"], schema, StringComparison.OrdinalIgnoreCase)).IsTrue();
        var implicitPath = (IReadOnlyList<object?>)row["p"]!;
        var explicitPath = (IReadOnlyList<object?>)row["q"]!;
        await Assert.That(implicitPath.Count).IsEqualTo(1);
        await Assert.That(explicitPath.Count).IsEqualTo(1);
        await Assert.That(string.Equals((string?)implicitPath[0], schema, StringComparison.OrdinalIgnoreCase)).IsTrue();
        await Assert.That(string.Equals((string?)explicitPath[0], schema, StringComparison.OrdinalIgnoreCase)).IsTrue();
        await Assert.That(row["active"] is true).IsTrue();
        await Assert.That(row["primary_visible"]).IsEqualTo(primaryVisible);
    }
}
