// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks descriptions after selecting an attached catalog and schema.</summary>
public sealed class SqlCatalogUseDescribeTests
{
    /// <summary>Resolves unqualified descriptions in the active catalog and explicit names in their owners.</summary>
    /// <param name="statement">Description statement.</param>
    /// <param name="name">Expected column name.</param>
    /// <param name="type">Expected column type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("DESCRIBE shared", "active_value", "VARCHAR")]
    [Arguments("DESC shared", "active_value", "VARCHAR")]
    [Arguments("SHOW shared", "active_value", "VARCHAR")]
    [Arguments("DESCRIBE shared_view", "active_value", "VARCHAR")]
    [Arguments("DESCRIBE archive.sales.shared", "active_value", "VARCHAR")]
    [Arguments("SHOW reactivedb.main.shared", "primary_value", "INTEGER")]
    [Arguments("DESCRIBE reactivedb.main.shared", "primary_value", "INTEGER")]
    [Arguments("DESC reactivedb.main.shared_view", "primary_value", "INTEGER")]
    [Arguments("DESCRIBE reactivedb.main.shared_view", "primary_value", "INTEGER")]
    [Arguments("DESCRIBE other.sales.shared", "other_value", "BIGINT")]
    [Arguments("SHOW other.sales.shared_view", "other_value", "BIGINT")]
    public async Task ActiveAndQualifiedDescriptions(string statement, string name, string type)
    {
        var token = CancellationToken.None;
        var primary = new Database();
        var archive = new Database();
        var other = new Database();
        _ = await primary.ExecuteBatchAsync(
            "CREATE TABLE shared (primary_value INTEGER); CREATE VIEW shared_view AS SELECT primary_value FROM shared",
            token);
        _ = await archive.ExecuteBatchAsync(
            "CREATE SCHEMA sales; CREATE TABLE sales.shared (active_value VARCHAR); "
            + "CREATE VIEW sales.shared_view AS SELECT active_value FROM sales.shared",
            token);
        _ = await other.ExecuteBatchAsync(
            "CREATE SCHEMA sales; CREATE TABLE sales.shared (other_value BIGINT); "
            + "CREATE VIEW sales.shared_view AS SELECT other_value FROM sales.shared",
            token);
        await using var connection = new DatabaseConnection(primary);
        await connection.AttachAsync("archive", archive, false, token);
        await connection.AttachAsync("other", other, false, token);
        _ = await connection.ExecuteSqlAsync("USE archive.sales", token);

        var columns = await connection.QuerySql(statement, token).ToArrayAsync();
        await Assert.That(columns.Length).IsEqualTo(1);
        await Assert.That(columns[0]["column_name"]).IsEqualTo(name);
        await Assert.That(columns[0]["column_type"]).IsEqualTo(type);
    }
}
