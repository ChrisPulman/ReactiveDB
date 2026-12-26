// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks DDL-08 generated values across mutation input mappings and returning projections.</summary>
public sealed class SqlGeneratedMutationTests
{
    /// <summary>Expected doubled.</summary>
    private const string Doubled = "doubled";

    /// <summary>Expected read items.</summary>
    private const string ReadItems = "SELECT id, doubled, qty FROM items";

    /// <summary>Writable columns surround a generated column so positional mappings must skip it.</summary>
    private const string Create = "CREATE TABLE items (id INT PRIMARY KEY DEFAULT 1, doubled INT GENERATED ALWAYS AS (qty * 2) VIRTUAL, qty INT DEFAULT 2)";

    /// <summary>Implicit, named, default and query inserts construct generated values before RETURNING.</summary>
    /// <param name="insert">Insert statement.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("INSERT INTO items VALUES (1, 2)")]
    [Arguments("INSERT INTO items BY POSITION SELECT 1 AS x, 2 AS y")]
    [Arguments("INSERT INTO items BY NAME SELECT 2 AS qty, 1 AS id")]
    [Arguments("INSERT INTO items (qty, id) VALUES (2, 1)")]
    [Arguments("INSERT INTO items (id) VALUES (1)")]
    [Arguments("INSERT INTO items DEFAULT VALUES")]
    public async Task InsertComputesReturning(string insert)
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(Create, token);
        var rows = await db.ExecuteReturningAsync($"{insert} RETURNING *", token);
        const int four = 4;
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0][Doubled]).IsEqualTo(four);
        await Assert.That(await SqlCriterionRows.ReadAsync(db.Current, ReadItems)).IsEqualTo("1|4|2");
    }

    /// <summary>Updates, conflict updates and merge branches recompute using the replacement row.</summary>
    /// <param name="mutation">Statement operating on the seeded row.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("UPDATE items SET qty = qty + 1")]
    [Arguments("UPDATE items SET qty = (SELECT 3)")]
    [Arguments("INSERT INTO items VALUES (1, 3) ON CONFLICT (id) DO UPDATE SET qty = excluded.qty")]
    [Arguments("INSERT OR REPLACE INTO items VALUES (1, 3)")]
    [Arguments("MERGE INTO items t USING (VALUES (1, 3)) s(id, qty) ON t.id = s.id WHEN MATCHED THEN UPDATE SET qty = s.qty")]
    [Arguments("MERGE INTO items t USING (VALUES (1, 3)) s(id, qty) ON t.id = s.id WHEN MATCHED THEN UPDATE")]
    [Arguments("MERGE INTO items t USING (VALUES (1, 3)) s(id, qty) ON t.id = s.id WHEN MATCHED THEN UPDATE BY POSITION")]
    public async Task ReplacementRecomputesReturning(string mutation)
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(Create, token);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1, 2)", token);
        var rows = await db.ExecuteReturningAsync($"{mutation} RETURNING doubled", token);
        const int six = 6;
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0][Doubled]).IsEqualTo(six);
        await Assert.That(await SqlCriterionRows.ReadAsync(db.Current, ReadItems)).IsEqualTo("1|6|3");
    }

    /// <summary>Merge inserts apply ordinary defaults and compute columns after source mapping.</summary>
    /// <param name="action">Merge insert action.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("INSERT")]
    [Arguments("INSERT BY NAME")]
    [Arguments("INSERT BY POSITION")]
    [Arguments("INSERT VALUES (s.id, s.qty)")]
    [Arguments("INSERT (id, qty) VALUES (s.id, s.qty)")]
    [Arguments("INSERT DEFAULT VALUES")]
    public async Task MergeInsertComputesReturning(string action)
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(Create, token);
        var rows = await db.ExecuteReturningAsync($"MERGE INTO items t USING (VALUES (1, 2)) s(id, qty) ON t.id = s.id WHEN NOT MATCHED THEN {action} RETURNING doubled", token);
        const int four = 4;
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0][Doubled]).IsEqualTo(four);
    }

    /// <summary>Generated targets fail during binding even when a statement cannot produce rows.</summary>
    /// <param name="mutation">Invalid mutation.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("INSERT INTO items (id, doubled, qty) VALUES (2, 4, 2)")]
    [Arguments("INSERT INTO items BY NAME SELECT 2 AS id, 4 AS doubled, 2 AS qty WHERE false")]
    [Arguments("INSERT INTO items VALUES (2, 4, 2)")]
    [Arguments("UPDATE items SET doubled = 4 WHERE false")]
    [Arguments("UPDATE items SET doubled = (SELECT 4) WHERE false")]
    [Arguments("INSERT INTO items VALUES (1, 3) ON CONFLICT (id) DO UPDATE SET doubled = excluded.doubled")]
    [Arguments("MERGE INTO items t USING (VALUES (1, 3)) s(id, qty) ON t.id = s.id WHEN MATCHED THEN UPDATE SET doubled = 6")]
    [Arguments("MERGE INTO items t USING (SELECT 1 AS id, 2 AS qty, 4 AS doubled WHERE false) s ON t.id = s.id WHEN MATCHED THEN UPDATE")]
    [Arguments("MERGE INTO items t USING (VALUES (2, 3)) s(id, qty) ON t.id = s.id WHEN NOT MATCHED THEN INSERT (id, doubled) VALUES (s.id, s.qty)")]
    [Arguments("MERGE INTO items t USING (SELECT 2 AS id, 2 AS qty, 4 AS doubled WHERE false) s ON t.id = s.id WHEN NOT MATCHED THEN INSERT BY NAME")]
    public async Task GeneratedTargetsFailWithoutChanges(string mutation)
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(Create, token);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1, 2)", token);
        await Assert.That(async () => await db.ExecuteSqlAsync(mutation, token)).Throws<FormatException>();
        await Assert.That(await SqlCriterionRows.ReadAsync(db.Current, ReadItems)).IsEqualTo("1|4|2");
    }

    /// <summary>A table containing only a generated constant accepts default rows and returns deleted values.</summary>
    /// <param name="insert">Insertion with an empty writable projection.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("INSERT INTO constants DEFAULT VALUES")]
    [Arguments("MERGE INTO constants t USING (VALUES (1)) s(id) ON false WHEN NOT MATCHED THEN INSERT DEFAULT VALUES")]
    public async Task GeneratedOnlyDefaultRows(string insert)
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE constants (answer INT GENERATED ALWAYS AS (42))", token);
        var rows = await db.ExecuteReturningAsync($"{insert} RETURNING answer", token);
        const int answer = 42;
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0]["answer"]).IsEqualTo(answer);
        await Assert.That(async () => await db.ExecuteSqlAsync("INSERT INTO constants (answer) VALUES (42)", token)).Throws<FormatException>();
        var removed = await db.ExecuteReturningAsync("DELETE FROM constants RETURNING answer", token);
        await Assert.That(removed.Count).IsEqualTo(1);
        await Assert.That(removed[0]["answer"]).IsEqualTo(answer);
        await Assert.That(await db.Current.QuerySql("SELECT * FROM constants", token).CountAsync(token)).IsEqualTo(0);
    }
}
