// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveUI.Primitives;

namespace ReactiveDB.Tests;

/// <summary>Exercises MERGE actions and returned rows.</summary>
public sealed class SqlMergeActionTests
{
    /// <summary>Action label.</summary>
    private const string ActionName = "merge_action";

    /// <summary>Update action.</summary>
    private const string Updated = "UPDATE";

    /// <summary>Insert action.</summary>
    private const string Inserted = "INSERT";

    /// <summary>Second key.</summary>
    private const int Two = 2;

    /// <summary>Third key.</summary>
    private const int Third = 3;

    /// <summary>Initial quantity.</summary>
    private const int Ten = 10;

    /// <summary>Matches conditional actions in order and returns deleted, updated, and inserted values.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ConditionalActionsReturnAffectedRows()
    {
        var db = await CreateAsync();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1, 10), (2, 20), (4, 40)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO changes VALUES (1, 0), (2, 5), (3, 30)", token);
        const string sql = "MERGE INTO items AS t USING changes AS s ON t.id = s.id "
            + "WHEN MATCHED AND s.qty = 0 THEN DELETE "
            + "WHEN MATCHED THEN UPDATE SET qty = t.qty + s.qty "
            + "WHEN NOT MATCHED THEN INSERT (id, qty) VALUES (s.id, s.qty) "
            + "RETURNING merge_action, id, qty";
        var rows = await db.ExecuteReturningAsync(sql, token);
        const int three = 3;
        const int twentyFive = 25;
        const int thirty = 30;
        const int forty = 40;
        await Assert.That(rows.Count).IsEqualTo(three);
        await Assert.That(FindRow(rows, 1)[ActionName]).IsEqualTo("DELETE");
        await Assert.That(FindRow(rows, 1)["qty"]).IsEqualTo(Ten);
        await Assert.That(FindRow(rows, Two)[ActionName]).IsEqualTo(Updated);
        await Assert.That(FindRow(rows, Two)["qty"]).IsEqualTo(twentyFive);
        await Assert.That(FindRow(rows, three)[ActionName]).IsEqualTo(Inserted);
        await Assert.That(FindRow(rows, three)["qty"]).IsEqualTo(thirty);
        var stored = await db.Current.QuerySql("SELECT id, qty FROM items ORDER BY id", token).ToArrayAsync(token);
        await Assert.That(stored.Length).IsEqualTo(three);
        await Assert.That(stored[0]["id"]).IsEqualTo(Two);
        await Assert.That(stored[0]["qty"]).IsEqualTo(twentyFive);
        await Assert.That(stored[1]["id"]).IsEqualTo(three);
        await Assert.That(stored[2]["qty"]).IsEqualTo(forty);
    }

    /// <summary>Uses shorthand name matching and actions to synchronize both sides.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task UsingColumnsAndShorthandActionsSynchronizeRows()
    {
        var db = await CreateAsync();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1, 10), (2, 20)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO changes VALUES (1, 15), (3, 30)", token);
        const string sql = "MERGE INTO items AS t USING changes AS s USING (id) "
            + "WHEN MATCHED THEN UPDATE WHEN NOT MATCHED THEN INSERT "
            + "WHEN NOT MATCHED BY SOURCE THEN DELETE RETURNING merge_action, id, qty";
        var rows = await db.ExecuteReturningAsync(sql, token);
        const int three = 3;
        const int fifteen = 15;
        await Assert.That(rows.Count).IsEqualTo(three);
        await Assert.That(FindRow(rows, 1)[ActionName]).IsEqualTo(Updated);
        await Assert.That(FindRow(rows, 1)["qty"]).IsEqualTo(fifteen);
        await Assert.That(FindRow(rows, Two)[ActionName]).IsEqualTo("DELETE");
        await Assert.That(FindRow(rows, three)[ActionName]).IsEqualTo(Inserted);
        var stored = await db.Current.QuerySql("SELECT id, qty FROM items ORDER BY id", token).ToArrayAsync(token);
        await Assert.That(stored.Length).IsEqualTo(Two);
        await Assert.That(stored[0]["qty"]).IsEqualTo(fifteen);
        await Assert.That(stored[1]["id"]).IsEqualTo(three);
    }

    /// <summary>Skips matched rows and returns only an inserted derived VALUES row.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task DoNothingOmitsRowsFromReturning()
    {
        var db = await CreateAsync();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1, 10)", token);
        const string sql = "MERGE INTO items AS t USING (VALUES (1, 99), (2, 20)) AS s(id, qty) ON t.id = s.id "
            + "WHEN MATCHED THEN DO NOTHING WHEN NOT MATCHED THEN INSERT (id, qty) VALUES (s.id, s.qty) "
            + "RETURNING merge_action, id, qty";
        var rows = await db.ExecuteReturningAsync(sql, token);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0][ActionName]).IsEqualTo(Inserted);
        await Assert.That(rows[0]["id"]).IsEqualTo(Two);
        var stored = await db.Current.QuerySql("SELECT qty FROM items WHERE id = 1", token).ToArrayAsync(token);
        await Assert.That(stored[0]["qty"]).IsEqualTo(Ten);
    }

    /// <summary>Evaluates a non-equality match and aligns inserted values by column name.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task NonEqualityAndInsertByName()
    {
        var db = await CreateAsync();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1, 10)", token);
        const string sql = "MERGE INTO items AS t USING (VALUES (15, 2), (30, 3)) AS s(qty, id) ON t.id < s.id AND s.qty < 20 "
            + "WHEN MATCHED THEN UPDATE SET qty = s.qty WHEN NOT MATCHED THEN INSERT BY NAME "
            + "RETURNING merge_action, id, qty";
        var rows = await db.ExecuteReturningAsync(sql, token);
        const int fifteen = 15;
        const int thirty = 30;
        await Assert.That(rows.Count).IsEqualTo(Two);
        await Assert.That(FindRow(rows, 1)["qty"]).IsEqualTo(fifteen);
        await Assert.That(FindRow(rows, Third)[ActionName]).IsEqualTo(Inserted);
        await Assert.That(FindRow(rows, Third)["qty"]).IsEqualTo(thirty);
    }

    /// <summary>Runs a typed merge on each subscription and returns only changed rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task TypedMergeSignal()
    {
        var db = new Database();
        var sales = new TableDefinition<int, (int Id, string Region, decimal Total)>("sales", static row => row.Id)
            .WithKeyColumn("id", static row => row.Id)
            .WithColumn("region", static row => row.Region)
            .WithColumn("amount", static row => row.Total)
            .WithRowFactory(static values => ((int)values["id"]!, (string)values["region"]!, (decimal)values["amount"]!));
        _ = await db.WriteAsync(
            async (tx, token) =>
            {
                _ = await tx.Create(sales).InsertAsync([(1, "East", 0M)], token);
            },
            CancellationToken.None);
        var signal = db.ExecuteReturningSignal("""
            MERGE INTO sales AS t
            USING (VALUES (1, 'East', 21.50), (5, 'West', 9.25)) AS s(id, region, amount)
            USING (id)
            WHEN MATCHED THEN UPDATE SET amount = s.amount
            WHEN NOT MATCHED THEN INSERT BY NAME
            RETURNING merge_action, id, amount
            """);
        await Assert.That(db.Current.Open(sales).Current.Rows.Count).IsEqualTo(1);
        var result = await signal.CollectArrayAsync();
        const int west = 5;
        const decimal expected = 9.25M;
        await Assert.That(FindRow(result, west)[ActionName]).IsEqualTo(Inserted);
        await Assert.That(db.Current.Open(sales).Current.Rows[west].Total).IsEqualTo(expected);
        var repeated = await signal.CollectArrayAsync();
        await Assert.That(FindRow(repeated, west)[ActionName]).IsEqualTo(Updated);
    }

    /// <summary>Creates the target and source tables.</summary>
    /// <returns>The initialized database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INT PRIMARY KEY, qty INT)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("CREATE TABLE changes (id INT PRIMARY KEY, qty INT)", CancellationToken.None);
        return db;
    }

    /// <summary>Finds a returned row by key without depending on mutation order.</summary>
    /// <param name="rows">Returned rows.</param>
    /// <param name="id">Expected key.</param>
    /// <returns>The matching row.</returns>
    /// <exception cref="InvalidOperationException">Expected row was absent.</exception>
    private static IReadOnlyDictionary<string, object?> FindRow(IReadOnlyList<IReadOnlyDictionary<string, object?>> rows, int id)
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
