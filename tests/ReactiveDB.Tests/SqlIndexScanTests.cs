// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies indexed reads and fallback to full predicate evaluation.</summary>
public sealed class SqlIndexScanTests
{
    /// <summary>Checks composite, partial, non-equality and repeated predicates.</summary>
    /// <param name="predicate">SQL expression.</param>
    /// <param name="expected">Matching count.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("id = 1", 1)]
    [Arguments("id = -9", 0)]
    [Arguments("sku = 'a''b AND c'", 1)]
    [Arguments("sku = 'missing'", 0)]
    [Arguments("code = 10 AND region = 'uk'", 2)]
    [Arguments("code = 10 AND id = 1", 1)]
    [Arguments("code = 10", 2)]
    [Arguments("code = 10 AND code = 10", 2)]
    [Arguments("code = 10 OR id = 3", 3)]
    [Arguments("code = 10 AND region IS NOT NULL", 2)]
    [Arguments("id = 1.2", 0)]
    [Arguments("id = 9999999999999999999999999", 0)]
    [Arguments("active = true", 2)]
    [Arguments("ratio = 1.5", 1)]
    [Arguments("weight = 1.5", 1)]
    public async Task QueryPredicate(string predicate, int expected)
    {
        var db = new Database();
        var token = CancellationToken.None;
        const string schema = "CREATE TABLE products (id BIGINT PRIMARY KEY, sku VARCHAR UNIQUE, code INT, region VARCHAR, active BOOLEAN, ratio REAL, weight DOUBLE)";
        const string insert = "INSERT INTO products VALUES (1,'a''b AND c',10,'uk',true,1.5,1.5), (2,'b',10,'uk',false,2,2), (3,NULL,NULL,'us',true,3,3)";
        _ = await db.ExecuteSqlAsync(schema, token);
        _ = await db.ExecuteSqlAsync(insert, token);
        _ = await db.ExecuteSqlAsync("CREATE INDEX region_code ON products(region, code)", token);
        _ = await db.ExecuteSqlAsync("CREATE INDEX enabled ON products(active)", token);
        var rows = db.Current.QuerySql($"SELECT id FROM products WHERE {predicate}", token);
        await Assert.That(await rows.CountAsync(token)).IsEqualTo(expected);
    }

    /// <summary>Combines independent query and enumeration lifetimes for both lookup paths.</summary>
    /// <param name="predicate">Indexed condition.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("id = 1")]
    [Arguments("code = 7")]
    public async Task LinkedCancellation(string predicate)
    {
        var db = new Database();
        using var producer = new CancellationTokenSource();
        using var consumer = new CancellationTokenSource();
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INT PRIMARY KEY, code INT)", producer.Token);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1,7)", producer.Token);
        _ = await db.ExecuteSqlAsync("CREATE INDEX by_code ON items(code)", producer.Token);
        var query = db.Current.QuerySql($"SELECT id FROM items WHERE {predicate}", producer.Token);
        await Assert.That(await query.CountAsync(consumer.Token)).IsEqualTo(1);
        await Assert.That((await query.FirstAsync(consumer.Token))["id"]).IsEqualTo(1);
        await producer.CancelAsync();
        await Assert.That(async () => await query.CountAsync(consumer.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Rejects missing fields and incompatible literals, even with indexes installed.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task InvalidPredicate()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE codes (id INT PRIMARY KEY, label TEXT UNIQUE)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO codes VALUES (1,'1')", token);
        await Assert.That(async () => await db.Current.QuerySql("SELECT id FROM codes WHERE unknown_field = 1", token).CountAsync(token)).Throws<FormatException>();
        await Assert.That(async () => await db.Current.QuerySql("SELECT id FROM codes WHERE id = '1'", token).CountAsync(token)).Throws<InvalidOperationException>();
        await Assert.That(async () => await db.Current.QuerySql("SELECT id FROM codes WHERE label = 1", token).CountAsync(token)).Throws<InvalidOperationException>();
    }

    /// <summary>Reads see their own index mutations and retain captured versions.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task StagedCatalog()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE data (id INT PRIMARY KEY, code INT)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("CREATE INDEX by_code ON data(code)", CancellationToken.None);
        _ = await db.WriteAsync(
            static async (tx, token) =>
            {
                _ = tx.Create(new TableDefinition<int, int>("typed", static id => id));
                _ = await tx.ExecuteSqlAsync("INSERT INTO data VALUES (1, 7), (2, 7), (3,NULL)", token);
                var before = tx.QuerySql("SELECT id FROM data WHERE code = 7", token);
                _ = await tx.ExecuteSqlAsync("UPDATE data SET code = NULL WHERE id = 1", token);
                _ = await tx.ExecuteSqlAsync("UPDATE data SET id = id WHERE id = 2", token);
                const int originalCount = 2;
                await Assert.That(await before.CountAsync(token)).IsEqualTo(originalCount);
                await Assert.That(await tx.QuerySql("SELECT id FROM data WHERE code = 7", token).CountAsync(token)).IsEqualTo(1);
                await Assert.That(async () => await tx.ExecuteSqlAsync("CREATE INDEX bad ON typed(id)", token)).Throws<FormatException>();
                await Assert.That(async () => await tx.ExecuteSqlAsync("CREATE INDEX bad ON data(code, CODE)", token)).Throws<FormatException>();
                _ = await tx.ExecuteSqlAsync("DROP INDEX BY_CODE", token);
                _ = await tx.ExecuteSqlAsync("CREATE UNIQUE INDEX by_code ON data(code)", token);
                _ = await tx.ExecuteSqlAsync("CREATE TABLE other (id INT)", token);
                _ = await tx.ExecuteSqlAsync("DROP INDEX by_code", token);
            },
            CancellationToken.None);
        await Assert.That(async () => await db.ExecuteSqlAsync("CREATE INDEX missing ON typed(id)", CancellationToken.None)).Throws<FormatException>();
    }
}
