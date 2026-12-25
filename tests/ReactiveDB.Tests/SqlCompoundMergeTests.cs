// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises compound MERGE matching through SQL mutations.</summary>
public sealed class SqlCompoundMergeTests
{
    /// <summary>Returned action column.</summary>
    private const string ActionName = "merge_action";

    /// <summary>Insert action label.</summary>
    private const string Inserted = "INSERT";

    /// <summary>Two rows or the second identity.</summary>
    private const int Two = 2;

    /// <summary>Three rows or the third identity.</summary>
    private const int Three = 3;

    /// <summary>Four rows.</summary>
    private const int Four = 4;

    /// <summary>Initial quantity of the first row.</summary>
    private const int Ten = 10;

    /// <summary>Updated quantity of the first row.</summary>
    private const int Eleven = 11;

    /// <summary>Initial quantity of the second row.</summary>
    private const int Twenty = 20;

    /// <summary>First inserted identity.</summary>
    private const int FirstInserted = 101;

    /// <summary>Second inserted identity.</summary>
    private const int SecondInserted = 102;

    /// <summary>Inserted identity for the reconciliation test.</summary>
    private const int ReconciledInserted = 104;

    /// <summary>Matches both shared columns and reconciles unmatched rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UsingColumnsMatchesBothAndReturnsActions()
    {
        var db = await CreateAsync();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1, 1, 1, 10), (2, 1, 2, 20), (3, 9, 9, 30)", token);
        const string sql = "MERGE INTO items t USING (VALUES (1, 1, 11, 101), (1, 3, 13, 104)) s(a, b, qty, id) USING (a, b) "
            + "WHEN MATCHED THEN UPDATE SET qty = s.qty "
            + "WHEN NOT MATCHED THEN INSERT (id, a, b, qty) VALUES (s.id, s.a, s.b, s.qty) "
            + "WHEN NOT MATCHED BY SOURCE THEN DELETE RETURNING merge_action, id, qty";
        var rows = await db.ExecuteReturningAsync(sql, token);
        await Assert.That(rows.Count).IsEqualTo(Four);
        await Assert.That(Find(rows, 1)[ActionName]).IsEqualTo("UPDATE");
        await Assert.That(Find(rows, 1)["qty"]).IsEqualTo(Eleven);
        await Assert.That(Find(rows, Two)[ActionName]).IsEqualTo("DELETE");
        await Assert.That(Find(rows, Three)[ActionName]).IsEqualTo("DELETE");
        await Assert.That(Find(rows, ReconciledInserted)[ActionName]).IsEqualTo(Inserted);
        var stored = await db.Current.QuerySql("SELECT id FROM items ORDER BY id", token).ToArrayAsync(token);
        await Assert.That(stored.Length).IsEqualTo(Two);
        await Assert.That(stored[0]["id"]).IsEqualTo(1);
        await Assert.That(stored[1]["id"]).IsEqualTo(ReconciledInserted);
    }

    /// <summary>Null-safe equality matches nulls while ordinary equality skips them.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MixedNullPoliciesApplyPerColumn()
    {
        var db = await CreateAsync();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1, NULL, 1, 10), (2, NULL, NULL, 20)", token);
        const string sql = "MERGE INTO items t USING (VALUES (NULL, 1, 11, 101), (NULL, NULL, 22, 102)) s(a, b, qty, id) "
            + "ON t.a IS NOT DISTINCT FROM s.a AND t.b = s.b "
            + "WHEN MATCHED THEN UPDATE SET qty = s.qty "
            + "WHEN NOT MATCHED THEN INSERT (id, a, b, qty) VALUES (s.id, s.a, s.b, s.qty) "
            + "RETURNING merge_action, id, qty";
        var rows = await db.ExecuteReturningAsync(sql, token);
        await Assert.That(rows.Count).IsEqualTo(Two);
        await Assert.That(Find(rows, 1)[ActionName]).IsEqualTo("UPDATE");
        await Assert.That(Find(rows, 1)["qty"]).IsEqualTo(Eleven);
        await Assert.That(Find(rows, SecondInserted)[ActionName]).IsEqualTo(Inserted);
        var stored = await db.Current.QuerySql("SELECT qty FROM items WHERE id = 2", token).ToArrayAsync(token);
        await Assert.That(stored[0]["qty"]).IsEqualTo(Twenty);
    }

    /// <summary>Shared-column equality does not match null in either key position.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UsingColumnsSkipsNullKeys()
    {
        var db = await CreateAsync();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1, NULL, 1, 10), (2, 1, NULL, 20)", token);
        const string sql = "MERGE INTO items t USING (VALUES (NULL, 1, 101), (1, NULL, 102)) s(a, b, id) USING (a, b) "
            + "WHEN MATCHED THEN DELETE WHEN NOT MATCHED THEN INSERT (id, a, b) VALUES (s.id, s.a, s.b) RETURNING merge_action, id";
        var rows = await db.ExecuteReturningAsync(sql, token);
        await Assert.That(rows.Count).IsEqualTo(Two);
        await Assert.That(Find(rows, FirstInserted)[ActionName]).IsEqualTo(Inserted);
        await Assert.That(Find(rows, SecondInserted)[ActionName]).IsEqualTo(Inserted);
        await Assert.That(await db.Current.QuerySql("SELECT id FROM items", token).CountAsync(token)).IsEqualTo(Four);
    }

    /// <summary>Multiple source matches abort all changes to the target.</summary>
    /// <param name="condition">Compound matching condition.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("USING (a, b)")]
    [Arguments("ON t.a IS NOT DISTINCT FROM s.a AND t.b = s.b")]
    public async Task DuplicateMatchesRollBack(string condition)
    {
        var db = await CreateAsync();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1, 1, 1, 10), (2, 2, 2, 20)", token);
        var sql = $"MERGE INTO items t USING (VALUES (1, 1, 11), (1, 1, 12), (2, 2, 21)) s(a, b, qty) {condition} WHEN MATCHED THEN UPDATE SET qty = s.qty";
        await Assert.That(async () => await db.ExecuteSqlAsync(sql, token)).Throws<InvalidOperationException>();
        var stored = await db.Current.QuerySql("SELECT qty FROM items ORDER BY id", token).ToArrayAsync(token);
        await Assert.That(stored.Length).IsEqualTo(Two);
        await Assert.That(stored[0]["qty"]).IsEqualTo(Ten);
        await Assert.That(stored[1]["qty"]).IsEqualTo(Twenty);
    }

    /// <summary>Preserves source order for duplicate unmatched keys.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DuplicateUnmatchedRowsReturnInSourceOrder()
    {
        var db = await CreateAsync();
        var token = CancellationToken.None;
        const string sql = "MERGE INTO items t USING (VALUES (7, 8, 3), (7, 8, 1), (7, 8, 2)) s(a, b, id) USING (a, b) "
            + "WHEN NOT MATCHED THEN INSERT (id, a, b) VALUES (s.id, s.a, s.b) RETURNING id";
        var rows = await db.ExecuteReturningAsync(sql, token);
        await Assert.That(rows.Count).IsEqualTo(Three);
        await Assert.That(rows[0]["id"]).IsEqualTo(Three);
        await Assert.That(rows[1]["id"]).IsEqualTo(1);
        await Assert.That(rows[2]["id"]).IsEqualTo(Two);
    }

    /// <summary>Creates a target with independent identity and match columns.</summary>
    /// <returns>The initialized database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INT PRIMARY KEY, a INT, b INT, qty INT)", CancellationToken.None);
        return db;
    }

    /// <summary>Finds a returned row by identity.</summary>
    /// <param name="rows">Returned rows.</param>
    /// <param name="id">Expected identity.</param>
    /// <returns>The matching row.</returns>
    /// <exception cref="InvalidOperationException">The row is missing.</exception>
    private static IReadOnlyDictionary<string, object?> Find(IReadOnlyList<IReadOnlyDictionary<string, object?>> rows, int id)
    {
        foreach (var row in rows)
        {
            if (Equals(row["id"], id))
            {
                return row;
            }
        }

        throw new InvalidOperationException($"Expected returned row with id {id}.");
    }
}
