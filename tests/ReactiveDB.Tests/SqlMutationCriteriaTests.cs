// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveUI.Primitives;
using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Checks the DML acceptance criteria whose exact effects need complete stored rows.</summary>
public sealed class SqlMutationCriteriaTests
{
    /// <summary>Rows of the two-column target.</summary>
    private const string ReadItems = "SELECT id, qty FROM items ORDER BY id";

    /// <summary>Two-column target with two rows.</summary>
    private const string Items = "CREATE TABLE items (id INTEGER PRIMARY KEY, qty INTEGER); INSERT INTO items VALUES (1,10),(2,20)";

    /// <summary>Rows inserted by <see cref="Items"/>.</summary>
    private const string OriginalItems = "1|10;2|20";

    /// <summary>Target whose identifier comes from a sequence.</summary>
    private const string Products = "CREATE SEQUENCE ids START 10; CREATE TABLE products (id BIGINT PRIMARY KEY DEFAULT nextval('ids'), "
        + "label VARCHAR DEFAULT 'unnamed', qty INTEGER DEFAULT 7)";

    /// <summary>Rows of the sequence-backed target.</summary>
    private const string ReadProducts = "SELECT id, label, qty FROM products ORDER BY id";

    /// <summary>Parent and child rows related by a foreign key.</summary>
    private const string Family = "CREATE TABLE p (id INTEGER PRIMARY KEY); CREATE TABLE c (pid INTEGER REFERENCES p(id)); "
        + "INSERT INTO p VALUES (1); INSERT INTO c VALUES (1)";

    /// <summary>Counts both sides of the relationship.</summary>
    private const string ReadFamily = "SELECT (SELECT count(*) FROM p) AS parents, (SELECT count(*) FROM c) AS children";

    /// <summary>Checks the affected count and stored rows of a successful statement.</summary>
    /// <param name="id">Criterion.</param>
    /// <param name="setup">Setup script.</param>
    /// <param name="sql">Mutation.</param>
    /// <param name="count">Affected rows.</param>
    /// <param name="query">Stored rows to read.</param>
    /// <param name="expected">Expected stored rows.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("DML-02", Products, "INSERT INTO products BY NAME SELECT 4 AS qty, 'y' AS label", 1L, ReadProducts, "10|y|4")]
    [Arguments("DML-02", Products, "INSERT INTO products BY NAME SELECT CAST(NULL AS INTEGER) AS qty, 'z' AS label", 1L, ReadProducts, "10|z|NULL")]
    [Arguments("DML-03", Items, "INSERT INTO items SELECT id + 10, qty FROM items", 2L, ReadItems, "1|10;2|20;11|10;12|20")]
    [Arguments("DML-08", Items, "INSERT OR IGNORE INTO items VALUES (1,99),(3,30)", 1L, ReadItems, "1|10;2|20;3|30")]
    [Arguments("DML-11", "CREATE TABLE items (id INTEGER PRIMARY KEY, qty INTEGER CHECK (qty > 0))", "INSERT INTO items VALUES (1,NULL),(2,5)", 2L, ReadItems, "1|NULL;2|5")]
    [Arguments("DML-13", Items, "UPDATE items SET qty = qty WHERE id = 1", 1L, ReadItems, OriginalItems)]
    [Arguments("DML-13", Items, "UPDATE items SET qty = qty WHERE id = 3", 0L, ReadItems, OriginalItems)]
    public async Task StoresExpectedRows(string id, string setup, string sql, long count, string query, string expected)
    {
        var database = new Database();
        await SetupAsync(database, setup);
        var affected = await database.ExecuteSqlAsync(sql, CancellationToken.None);
        await Assert.That((id, affected)).IsEqualTo((id, count));
        await Assert.That(await SqlCriterionRows.ReadAsync(database.Current, query)).IsEqualTo(expected);
    }

    /// <summary>A failed statement keeps the published snapshot, including rows prepared before the failure.</summary>
    /// <param name="id">Criterion.</param>
    /// <param name="setup">Setup script.</param>
    /// <param name="sql">Failing mutation.</param>
    /// <param name="error">Expected exception type.</param>
    /// <param name="message">Stable part of the diagnostic.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("DML-02", Products, "INSERT INTO products BY NAME SELECT 4 AS missing", typeof(FormatException), "missing")]
    [Arguments("DML-03", Items, "INSERT INTO items SELECT id + 10, CAST(CASE WHEN id = 2 THEN 'bad' ELSE '5' END AS INTEGER) FROM items ORDER BY id", typeof(FormatException), "INTEGER")]
    [Arguments(
        "DML-05",
        "CREATE TABLE items (id INTEGER PRIMARY KEY, qty INTEGER NOT NULL); INSERT INTO items VALUES (1,10)",
        "UPDATE items SET qty = DEFAULT WHERE id = 1",
        typeof(InvalidOperationException),
        "qty")]
    [Arguments(
        "DML-08",
        "CREATE TABLE items (id INTEGER PRIMARY KEY, qty INTEGER CHECK (qty > 0)); INSERT INTO items VALUES (1,10)",
        "INSERT OR IGNORE INTO items VALUES (3,30),(4,0)",
        typeof(InvalidOperationException),
        "CHECK")]
    [Arguments(
        "DML-08",
        "CREATE TABLE items (id INTEGER PRIMARY KEY, qty INTEGER UNIQUE); INSERT INTO items VALUES (1,10),(2,20)",
        "INSERT INTO items VALUES (3,30),(1,40) ON CONFLICT (id) DO UPDATE SET qty = 20",
        typeof(InvalidOperationException),
        "UNIQUE")]
    [Arguments(
        "DML-10",
        Items,
        "MERGE INTO items t USING (VALUES (2,1),(2,2)) s(id,qty) ON t.id = s.id WHEN MATCHED THEN UPDATE SET qty = s.qty",
        typeof(InvalidOperationException),
        "same target row")]
    public async Task FailedStatementKeepsSnapshot(string id, string setup, string sql, Type error, string message)
    {
        var database = new Database();
        await SetupAsync(database, setup);
        var before = database.Current;
        var thrown = await Assert.That(async () => await database.ExecuteSqlAsync(sql, CancellationToken.None)).Throws<Exception>();
        await Assert.That((id, thrown!.GetType())).IsEqualTo((id, error));
        await Assert.That(thrown.Message).Contains(message);
        await Assert.That(database.Current).IsSameReferenceAs(before);
    }

    /// <summary>DML-05 uses the default that is current when the update runs.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task UpdateUsesAlteredDefault()
    {
        var database = new Database();
        await SetupAsync(database, "CREATE TABLE items (id INTEGER PRIMARY KEY, qty INTEGER DEFAULT 7); INSERT INTO items VALUES (1,10),(2,20)");
        _ = await database.ExecuteSqlAsync("ALTER TABLE items ALTER COLUMN qty SET DEFAULT 9", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("UPDATE items SET qty = DEFAULT WHERE id = 1", CancellationToken.None);
        await Assert.That(await SqlCriterionRows.ReadAsync(database.Current, ReadItems)).IsEqualTo("1|9;2|20");
    }

    /// <summary>DML-07 returns the combined quantity, then nothing when the action predicate is false.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task ConflictUpdateHonorsPredicate()
    {
        const string upsert = "INSERT INTO t VALUES (1,3) ON CONFLICT (id) DO UPDATE SET qty = t.qty + EXCLUDED.qty";
        var database = new Database();
        await SetupAsync(database, "CREATE TABLE t (id INTEGER PRIMARY KEY, qty INTEGER); INSERT INTO t VALUES (1,10)");
        var updated = await database.ExecuteReturningAsync($"{upsert} RETURNING qty", CancellationToken.None);
        await Assert.That(SqlCriterionRows.Format(updated)).IsEqualTo("13");
        var skipped = await database.ExecuteReturningAsync($"{upsert} WHERE t.qty < 0 RETURNING qty", CancellationToken.None);
        await Assert.That(skipped.Count).IsEqualTo(0);
        await Assert.That(await SqlCriterionRows.ReadAsync(database.Current, "SELECT id, qty FROM t")).IsEqualTo("1|13");
    }

    /// <summary>DML-12 removes a child and its parent together, and restores both on rollback.</summary>
    /// <param name="end">Transaction terminator.</param>
    /// <param name="expected">Remaining parent and child counts.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("COMMIT", "0|0")]
    [Arguments("ROLLBACK", "1|1")]
    public async Task RelatedDeletesFollowTransaction(string end, string expected)
    {
        var database = new Database();
        await SetupAsync(database, Family);
        await Assert.That(async () => await database.ExecuteSqlAsync("DELETE FROM p WHERE id = 1", CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(await SqlCriterionRows.ReadAsync(database.Current, ReadFamily)).IsEqualTo("1|1");
        _ = await database.ExecuteBatchAsync($"BEGIN; DELETE FROM c WHERE pid = 1; DELETE FROM p WHERE id = 1; {end}", CancellationToken.None);
        await Assert.That(await SqlCriterionRows.ReadAsync(database.Current, ReadFamily)).IsEqualTo(expected);
    }

    /// <summary>DML-13 returns a row whose assigned value is unchanged.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task UnchangedUpdateReturnsRow()
    {
        var database = new Database();
        await SetupAsync(database, Items);
        var rows = await database.ExecuteReturningAsync("UPDATE items SET qty = qty WHERE id = 1 RETURNING id", CancellationToken.None);
        await Assert.That(SqlCriterionRows.Format(rows)).IsEqualTo("1");
    }

    /// <summary>DML-15 rejects the second of two overlapping transactions and allows distinct keys to commit.</summary>
    /// <param name="key">Value of the later unique key.</param>
    /// <param name="message">Diagnostic from a serial retry, or an empty string when it commits.</param>
    /// <param name="expected">Stored rows after the retry.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("10", "UNIQUE", "1|10")]
    [Arguments("20", "", "1|10;2|20")]
    public async Task OverlappingUniqueKeysConflict(string key, string message, string expected)
    {
        var database = new Database();
        await SetupAsync(database, "CREATE TABLE items (id INTEGER PRIMARY KEY, qty INTEGER UNIQUE)");
        var insert = $"INSERT INTO items VALUES (2,{key})";
        var conflict = await Assert.That(async () => await database.WriteAsync(
            async (transaction, token) =>
            {
                _ = await transaction.ExecuteSqlAsync(insert, token);
                _ = await database.ExecuteSqlAsync("INSERT INTO items VALUES (1,10)", token);
            },
            CancellationToken.None)).Throws<InvalidOperationException>();
        await Assert.That(conflict!.Message).StartsWith("Transaction conflict.");
        await Assert.That(await SqlCriterionRows.ReadAsync(database.Current, ReadItems)).IsEqualTo("1|10");
        if (message.Length == 0)
        {
            _ = await database.ExecuteSqlAsync(insert, CancellationToken.None);
        }
        else
        {
            var duplicate = await Assert.That(async () => await database.ExecuteSqlAsync(insert, CancellationToken.None)).Throws<InvalidOperationException>();
            await Assert.That(duplicate!.Message).Contains(message);
        }

        await Assert.That(await SqlCriterionRows.ReadAsync(database.Current, ReadItems)).IsEqualTo(expected);
    }

    /// <summary>DML-16 compares direct execution with a cold signal, then subscribes again.</summary>
    /// <param name="sql">Mutation without its RETURNING clause.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("INSERT INTO items SELECT max(id) + 1, 5 FROM items")]
    [Arguments("UPDATE items SET qty = items.qty + s.qty FROM (VALUES (1,5),(2,6)) s(id,qty) WHERE items.id = s.id")]
    [Arguments("DELETE FROM items USING (VALUES (1),(1),(NULL)) s(id) WHERE items.id = s.id")]
    [Arguments("INSERT INTO items VALUES (1,3),(4,40) ON CONFLICT (id) DO UPDATE SET qty = items.qty + EXCLUDED.qty")]
    [Arguments(
        "MERGE INTO items USING (VALUES (1,5),(3,30)) s(id,qty) ON items.id = s.id WHEN MATCHED THEN UPDATE SET qty = items.qty + s.qty WHEN NOT MATCHED THEN INSERT "
            + "(id,qty) VALUES (s.id,s.qty)")]
    public async Task ColdSignalsMatchDirectExecution(string sql)
    {
        var direct = new Database();
        var reactive = new Database();
        await SetupAsync(direct, Items);
        await SetupAsync(reactive, Items);
        var before = reactive.Current;
        var returning = reactive.ExecuteReturningSignal($"{sql} RETURNING id, qty");
        var counting = reactive.ExecuteSqlSignal(sql);
        await Assert.That(reactive.Current).IsSameReferenceAs(before);
        const int subscriptions = 2;
        for (var subscription = 0; subscription < subscriptions; subscription++)
        {
            var expected = await direct.ExecuteReturningAsync($"{sql} RETURNING id, qty", CancellationToken.None);
            var actual = await returning.CollectArrayAsync();
            await Assert.That(SqlCriterionRows.FormatUnordered(actual)).IsEqualTo(SqlCriterionRows.FormatUnordered(expected));
            await AssertSameItemsAsync(direct, reactive);
            var count = await direct.ExecuteSqlAsync(sql, CancellationToken.None);
            await Assert.That(await counting.CollectArrayAsync()).IsEquivalentTo([count]);
            await AssertSameItemsAsync(direct, reactive);
        }
    }

    /// <summary>DML-16 reports the same constraint failure from both execution paths.</summary>
    /// <param name="sql">Failing mutation.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("INSERT INTO items VALUES (3,30),(1,10)")]
    [Arguments("UPDATE items SET id = s.id FROM (VALUES (2)) s(id) WHERE items.id = 1")]
    [Arguments("INSERT INTO items VALUES (1,3) ON CONFLICT (id) DO UPDATE SET id = 2")]
    [Arguments("MERGE INTO items USING (VALUES (1),(1)) s(id) ON items.id = s.id WHEN MATCHED THEN DELETE")]
    public async Task ColdSignalsReportSameErrors(string sql)
    {
        var database = new Database();
        await SetupAsync(database, Items);
        var before = database.Current;
        var direct = await Assert.That(async () => await database.ExecuteSqlAsync(sql, CancellationToken.None)).Throws<InvalidOperationException>();
        var reactive = await Assert.That(async () => await database.ExecuteSqlSignal(sql).CollectArrayAsync()).Throws<InvalidOperationException>();
        await Assert.That(reactive!.Message).IsEqualTo(direct!.Message);
        await Assert.That(database.Current).IsSameReferenceAs(before);
    }

    /// <summary>Compares the stored rows of two databases.</summary>
    /// <param name="direct">Database changed through asynchronous calls.</param>
    /// <param name="reactive">Database changed through signals.</param>
    /// <returns>Completion.</returns>
    private static async Task AssertSameItemsAsync(Database direct, Database reactive)
    {
        var expected = await SqlCriterionRows.ReadAsync(direct.Current, ReadItems);
        await Assert.That(await SqlCriterionRows.ReadAsync(reactive.Current, ReadItems)).IsEqualTo(expected);
    }
}
