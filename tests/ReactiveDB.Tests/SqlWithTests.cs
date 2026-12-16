// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises named SQL common table expressions against database views.</summary>
public sealed class SqlWithTests
{
    /// <summary>The second input value.</summary>
    private const int Two = 2;

    /// <summary>The third input value.</summary>
    private const int Three = 3;

    /// <summary>Resolves successive CTEs from the results of their predecessors.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DependentExpressions()
    {
        var snapshot = await PrepareAsync();
        const string sql = "WITH first AS (SELECT id FROM a WHERE id >= 2), second AS (SELECT id FROM first WHERE id < 3) SELECT id FROM second";
        var rows = await snapshot.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["id"]).IsEqualTo(Two);
    }

    /// <summary>Uses declared CTE column names for downstream projection and filtering.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ColumnListRenamesProjection()
    {
        var snapshot = await PrepareAsync();
        const string sql = "WITH renamed (key, amount) AS (SELECT id, x FROM a) SELECT key, amount FROM renamed WHERE key = 2";
        var rows = await snapshot.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["key"]).IsEqualTo(Two);
        await Assert.That(rows[0]["amount"]).IsEqualTo(Two);
    }

    /// <summary>Joins CTEs on a shared column and retains their distinct fields.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task JoinExpressionsUsingSharedColumn()
    {
        var snapshot = await PrepareAsync();
        const string sql = "WITH left_rows AS (SELECT id, x FROM a), right_rows AS (SELECT id, y FROM b) SELECT id, x, y FROM left_rows JOIN right_rows USING (id)";
        var rows = await snapshot.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["id"]).IsEqualTo(Two);
        await Assert.That(rows[0]["x"]).IsEqualTo(Two);
        await Assert.That(rows[0]["y"]).IsEqualTo(Two);
    }

    /// <summary>Gives a CTE precedence over a catalog table with the same name.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ExpressionShadowsCatalogTable()
    {
        var snapshot = await PrepareAsync();
        const string sql = "WITH a AS (SELECT id FROM b WHERE id = 3) SELECT id FROM a";
        var rows = await snapshot.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["id"]).IsEqualTo(Three);
        var original = await snapshot.QuerySql("SELECT id FROM a ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(original.Length).IsEqualTo(Two);
        await Assert.That(original[0]["id"]).IsEqualTo(1);
    }

    /// <summary>Evaluates CTEs against the transaction view while preserving prior snapshots.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task TransactionUsesCurrentView()
    {
        var database = new Database();
        var definition = new TableDefinition<int, int>("a", static value => value).WithColumn("id", static value => value);
        _ = await database.WriteAsync(
            async (transaction, token) =>
            {
                _ = await transaction.Create(definition).InsertAsync([1], token);
            },
            CancellationToken.None);
        var snapshot = database.Current;
        const string sql = "WITH selected AS (SELECT id FROM a) SELECT id FROM selected ORDER BY id";
        _ = await database.WriteAsync(
            async (transaction, token) =>
            {
                _ = await transaction.Open(definition).InsertAsync([Two], token);
                var query = transaction.QuerySql(sql, token);
                _ = await transaction.Open(definition).InsertAsync([Three], token);
                var rows = await query.ToArrayAsync(token);
                await Assert.That(await query.CountAsync(token)).IsEqualTo(Two);
                await Assert.That(rows.Length).IsEqualTo(Two);
                await Assert.That(rows[1]["id"]).IsEqualTo(Two);
            },
            CancellationToken.None);
        var oldRows = await snapshot.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(oldRows.Length).IsEqualTo(1);
        await Assert.That(oldRows[0]["id"]).IsEqualTo(1);
    }

    /// <summary>Joins derived inputs and catalog tables in either order.</summary>
    /// <param name="sql">Mixed query.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("SELECT x, y FROM (SELECT * FROM a) JOIN b USING (id)")]
    [Arguments("SELECT x, y FROM a JOIN (SELECT * FROM b) AS sub USING (id)")]
    [Arguments("SELECT x, y FROM (SELECT * FROM a) AS first JOIN (SELECT * FROM b) second USING (id)")]
    public async Task MixedJoin(string sql)
    {
        var snapshot = await PrepareAsync();
        var row = await snapshot.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row.Count).IsEqualTo(Two);
    }

    /// <summary>Creates two catalog tables with one common key.</summary>
    /// <returns>The committed database view.</returns>
    private static async Task<DatabaseSnapshot> PrepareAsync()
    {
        var database = new Database();
        var left = new TableDefinition<int, int>("a", static value => value).WithColumn("id", static value => value).WithColumn("x", static value => value);
        var right = new TableDefinition<int, int>("b", static value => value).WithColumn("id", static value => value).WithColumn("y", static value => value);
        _ = await database.WriteAsync(
            async (transaction, token) =>
            {
                _ = await transaction.Create(left).InsertAsync([1, Two], token);
                _ = await transaction.Create(right).InsertAsync([Two, Three], token);
            },
            CancellationToken.None);
        return database.Current;
    }
}
