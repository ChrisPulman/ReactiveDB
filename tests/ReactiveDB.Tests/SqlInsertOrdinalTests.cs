// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises positional binding of insertion queries.</summary>
public sealed class SqlInsertOrdinalTests
{
    /// <summary>Quantity supplied through a bound parameter.</summary>
    private const int BoundQuantity = 7;

    /// <summary>Identifier supplied through a bound parameter.</summary>
    private const int BoundId = 3;

    /// <summary>Inserts every source position independently of its output label.</summary>
    /// <param name="sql">The insertion statement.</param>
    /// <param name="id">Expected stored identifier.</param>
    /// <param name="qty">Expected stored quantity.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("INSERT INTO items SELECT 3,3", 3, 3)]
    [Arguments("INSERT INTO items (qty, id) SELECT 7 AS n, 3 AS n", 3, 7)]
    [Arguments("INSERT INTO items BY POSITION SELECT 3 AS __rdb_insert_1, 7 AS __rdb_insert_1", 3, 7)]
    [Arguments("INSERT INTO items SELECT 3 AS n, 7 AS \"n\"", 3, 7)]
    [Arguments("INSERT INTO items SELECT 3 AS \"same label\", 7 AS \"same label\"", 3, 7)]
    [Arguments("INSERT INTO items SELECT v + 1, v + 1 FROM incoming", 4, 4)]
    [Arguments("WITH source AS (SELECT v FROM incoming) INSERT INTO items SELECT v, v FROM source", 3, 3)]
    [Arguments("WITH source (key_value, qty_value) AS (SELECT 3 AS n, 7 AS n) INSERT INTO items SELECT * FROM source", 3, 7)]
    [Arguments("WITH source (key_value, qty_value) AS (SELECT v, v FROM incoming) INSERT INTO items SELECT * FROM source", 3, 3)]
    [Arguments("INSERT INTO items WITH source AS (SELECT v FROM incoming) SELECT v, v FROM source", 3, 3)]
    [Arguments("INSERT INTO items SELECT 3 AS n, 7 AS n UNION SELECT 3 AS n, 7 AS n", 3, 7)]
    [Arguments("INSERT INTO items SELECT 3 AS n, 7 AS n INTERSECT SELECT 3 AS n, 7 AS n", 3, 7)]
    [Arguments("INSERT INTO items SELECT 3 AS n, 7 AS n EXCEPT SELECT 3 AS n, 8 AS n", 3, 7)]
    [Arguments("INSERT INTO items SELECT 4 AS n, 2 AS n UNION ALL SELECT 3 AS n, 7 AS n ORDER BY 2 DESC LIMIT 1", 3, 7)]
    [Arguments("INSERT INTO items SELECT * FROM (SELECT v FROM incoming) l CROSS JOIN other r", 3, 7)]
    [Arguments("INSERT INTO items SELECT v AS n, v + 4 AS n FROM incoming ORDER BY 2 DESC LIMIT 1", 3, 7)]
    [Arguments("INSERT INTO items SELECT min(v), min(v) FROM incoming", 3, 3)]
    [Arguments("INSERT INTO items SELECT (SELECT 3), (SELECT 7)", 3, 7)]
    [Arguments("INSERT INTO items SELECT (SELECT 3), (SELECT 7) FROM incoming", 3, 7)]
    public async Task InsertSelectBindsPositions(string sql, int id, int qty)
    {
        var db = await CreateAsync();
        var token = CancellationToken.None;
        await Assert.That(await db.ExecuteSqlAsync(sql, token)).IsEqualTo(1L);
        var rows = await db.Current.QuerySql("SELECT id, qty FROM items", token).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["id"]).IsEqualTo(id);
        await Assert.That(rows[0]["qty"]).IsEqualTo(qty);
    }

    /// <summary>Preserves expression values when an expression reads its written alias.</summary>
    /// <param name="source">Projection of the alias function twice.</param>
    /// <param name="expected">The written alias or the input name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT alias(v), alias(v) FROM incoming", "v")]
    [Arguments("SELECT alias(v) AS label, alias(v) AS label FROM incoming", "label")]
    [Arguments("SELECT alias(v) AS label, alias(v) AS label FROM incoming GROUP BY v", "label")]
    [Arguments("SELECT alias(v) AS label, alias(v) AS label FROM incoming ORDER BY row_number() OVER (ORDER BY v)", "label")]
    public async Task PositionalKeysDoNotChangeAliasExpressionValues(string source, string expected)
    {
        var db = await CreateAsync();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE names (first_name TEXT PRIMARY KEY, second_name TEXT)", token);
        _ = await db.ExecuteSqlAsync($"INSERT INTO names {source}", token);
        var rows = await db.Current.QuerySql("SELECT * FROM names", token).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["first_name"]).IsEqualTo(expected);
        await Assert.That(rows[0]["second_name"]).IsEqualTo(expected);
    }

    /// <summary>Returns target values for duplicate source labels, including conflict updates.</summary>
    /// <param name="sql">The insertion statement.</param>
    /// <param name="qty">Expected returned quantity.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("INSERT INTO items SELECT 3,3 RETURNING qty", 3)]
    [Arguments("INSERT INTO items SELECT 1 AS n, 7 AS n ON CONFLICT (id) DO UPDATE SET qty = excluded.qty RETURNING qty", 7)]
    public async Task InsertSelectReturningUsesTargetNames(string sql, int qty)
    {
        var db = await CreateAsync();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1, 0)", token);
        var rows = await db.ExecuteReturningAsync(sql, token);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0]["qty"]).IsEqualTo(qty);
    }

    /// <summary>Executes a prepared insertion with repeated source labels and independent parameter values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PreparedInsertSelectBindsParametersByPosition()
    {
        var db = await CreateAsync();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("PREPARE add_item AS INSERT INTO items (qty, id) SELECT $1 AS n, $2 AS n", token);
        await Assert.That(await db.ExecuteSqlAsync("EXECUTE add_item(7, 3)", token)).IsEqualTo(1L);
        var rows = await db.Current.QuerySql("SELECT qty FROM items WHERE id = 3", token).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["qty"]).IsEqualTo(BoundQuantity);
    }

    /// <summary>Binds parameters through the command API before projecting the insertion source.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ParameterizedInsertSelectBindsPositions()
    {
        var db = await CreateAsync();
        var insert = SqlParameters.Prepare("INSERT INTO items SELECT $1 AS n, $2 AS n");
        await Assert.That(await insert.Bind(BoundId, BoundQuantity).ExecuteAsync(db)).IsEqualTo(1L);
        var rows = await db.Current.QuerySql("SELECT qty FROM items WHERE id = 3", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(1);
        await Assert.That(rows[0]["qty"]).IsEqualTo(BoundQuantity);
    }

    /// <summary>Reports a source width mismatch even when all source labels match.</summary>
    /// <param name="sql">An insertion with too many source positions.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("INSERT INTO items SELECT 3,3,3")]
    [Arguments("INSERT INTO items (id) SELECT 3,3")]
    [Arguments("INSERT INTO items SELECT v,v,v FROM incoming WHERE v < 0")]
    public async Task InsertSelectRejectsWidthMismatch(string sql)
    {
        var db = await CreateAsync();
        var error = await Assert.That(async () => await db.ExecuteSqlAsync(sql, CancellationToken.None)).Throws<FormatException>();
        await Assert.That(error!.Message).Contains("column count");
    }

    /// <summary>Rejects a malformed CTE before publishing insertion rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InsertWithMalformedDefinitionFails()
    {
        var db = await CreateAsync();
        var token = CancellationToken.None;
        await Assert.That(async () => await db.ExecuteSqlAsync("WITH source INSERT INTO items SELECT 3,3", token)).Throws<FormatException>();
        var rows = await db.Current.QuerySql("SELECT * FROM items", token).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(0);
    }

    /// <summary>Preserves duplicate-label validation on a standalone query.</summary>
    /// <param name="sql">A standalone query with duplicate labels.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT 3,3")]
    [Arguments("SELECT 3 AS n, 7 AS \"n\"")]
    public async Task SelectStillRejectsDuplicateLabels(string sql)
    {
        var db = new Database();
        var error = await Assert.That(async () => await db.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
        await Assert.That(error!.Message).IsEqualTo("Duplicate projection column.");
    }

    /// <summary>Requires unique labels where the query or insertion explicitly matches columns by name.</summary>
    /// <param name="sql">A name-matched operation with duplicate labels.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("INSERT INTO items BY NAME SELECT 3 AS id, 7 AS id")]
    [Arguments("INSERT INTO items SELECT 3 AS n, 7 AS n UNION BY NAME SELECT 3 AS n, 7 AS qty")]
    [Arguments("INSERT INTO items SELECT 3 AS id, 7 AS qty UNION BY NAME SELECT 3 AS id, 7 AS id")]
    public async Task NameMatchingStillRejectsDuplicateLabels(string sql)
    {
        var db = await CreateAsync();
        var error = await Assert.That(async () => await db.ExecuteSqlAsync(sql, CancellationToken.None)).Throws<FormatException>();
        await Assert.That(error!.Message).IsEqualTo("Duplicate projection column.");
    }

    /// <summary>Creates the target and two one-column sources with the same column name.</summary>
    /// <returns>The initialized database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INT PRIMARY KEY, qty INT)", token);
        _ = await db.ExecuteSqlAsync("CREATE TABLE incoming (v INT PRIMARY KEY, __rdb_insert_1 INT)", token);
        _ = await db.ExecuteSqlAsync("CREATE TABLE other (v INT PRIMARY KEY)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO incoming (v) VALUES (3)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO other VALUES (7)", token);
        return db;
    }
}
