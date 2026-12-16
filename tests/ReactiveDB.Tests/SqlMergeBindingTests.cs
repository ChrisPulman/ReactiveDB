// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises merge planning and atomicity at statement boundaries.</summary>
public sealed class SqlMergeBindingTests
{
    /// <summary>Shared destination.</summary>
    private const string CreateItems = "CREATE TABLE items (id INT PRIMARY KEY, qty INT DEFAULT 1)";

    /// <summary>One source row.</summary>
    private const string Prefix = "MERGE INTO items t USING (VALUES (1)) s(id) ";

    /// <summary>Rejects missing and misplaced clauses before execution.</summary>
    /// <param name="tail">Invalid match or action.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("ON true")]
    [Arguments("ON true WHEN MATCHED THEN DELETE WHEN MATCHED")]
    [Arguments("ON WHEN MATCHED THEN DELETE")]
    [Arguments("WHEN true WHEN MATCHED THEN DELETE")]
    [Arguments("ON true THEN MATCHED THEN DELETE")]
    [Arguments("ON true WHEN MATCHED WHEN DELETE")]
    [Arguments("ON true WHEN OTHER THEN DELETE")]
    [Arguments("ON true WHEN MATCHED THEN REMOVE")]
    [Arguments("ON true WHEN MATCHED THEN INSERT")]
    [Arguments("ON true WHEN NOT MATCHED THEN UPDATE")]
    [Arguments("ON true WHEN MATCHED THEN DELETE WHEN MATCHED THEN DO NOTHING")]
    [Arguments("ON true WHEN NOT MATCHED BY SOURCE THEN UPDATE")]
    [Arguments("USING (id OR true) WHEN MATCHED THEN DELETE")]
    [Arguments("USING id WHEN MATCHED THEN DELETE")]
    [Arguments("USING (id WHEN MATCHED THEN DELETE")]
    public async Task InvalidMerge(string tail)
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(CreateItems, token);
        await Assert.That(async () => await db.ExecuteSqlAsync(Prefix + tail, token)).Throws<FormatException>();
    }

    /// <summary>Rejects a second change to one target under both match strategies.</summary>
    /// <param name="condition">Comparison selecting both rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("t.id = s.id")]
    [Arguments("t.id >= s.id")]
    public async Task MultipleActionsRollBack(string condition)
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(CreateItems, token);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1, 1)", token);
        var sql = $"MERGE INTO items t USING (VALUES (1), (1)) s(id) ON {condition} WHEN MATCHED THEN DELETE";
        await Assert.That(async () => await db.ExecuteSqlAsync(sql, token)).Throws<InvalidOperationException>();
        await Assert.That(await db.Current.QuerySql("SELECT id FROM items", token).CountAsync(token)).IsEqualTo(1);
    }

    /// <summary>Tests unmatched inserts with defaults and conditional update selection.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ConditionsAndDefaults()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(CreateItems, token);
        const string insert = "ON t.id = s.id WHEN NOT MATCHED BY TARGET AND s.id = 1 THEN INSERT (id) VALUES (s.id) RETURNING merge_action, *";
        var rows = await db.ExecuteReturningAsync($"{Prefix}{insert}", token);
        await Assert.That(rows[0]["qty"]).IsEqualTo(1);
        const string skip = "USING (id) WHEN MATCHED AND t.qty > 1 THEN DELETE WHEN NOT MATCHED THEN INSERT DEFAULT VALUES";
        await Assert.That(await db.ExecuteSqlAsync($"{Prefix}{skip}", token)).IsEqualTo(0L);
        const string update = "ON t.id = s.id WHEN MATCHED THEN UPDATE SET qty = CASE WHEN s.id = 1 THEN 2 ELSE 0 END RETURNING qty";
        var updated = await db.ExecuteReturningAsync($"{Prefix}{update}", token);
        const int two = 2;
        await Assert.That(updated[0]["qty"]).IsEqualTo(two);
    }

    /// <summary>Exercises null keys, absent source rows and named updates.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task NullableKeys()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INT, qty INT)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (NULL, 1), (1, 0)", token);
        const string source = "MERGE INTO items t USING (VALUES (2, NULL)) s(qty, id) ";
        const string actions = "WHEN MATCHED THEN UPDATE BY NAME WHEN NOT MATCHED BY SOURCE AND t.id = 1 THEN DELETE";
        var changes = await db.ExecuteSqlAsync($"{source}ON t.id = s.id {actions}", token);
        await Assert.That(changes).IsEqualTo(1L);
        var matches = await db.ExecuteReturningAsync($"{source}ON t.id IS NOT DISTINCT FROM s.id {actions} RETURNING qty", token);
        const int two = 2;
        await Assert.That(matches[0]["qty"]).IsEqualTo(two);
    }

    /// <summary>Checks a source-only default insert and target-only update together.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReconcilesBothUnmatchedSides()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INT DEFAULT 2, qty INT DEFAULT 1)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (0, 0)", token);
        const string tail = "ON t.id = s.id WHEN NOT MATCHED BY SOURCE THEN UPDATE SET qty = DEFAULT WHEN NOT MATCHED THEN INSERT DEFAULT VALUES";
        var changed = await db.ExecuteSqlAsync($"{Prefix}{tail}", token);
        const int two = 2;
        await Assert.That(changed).IsEqualTo((long)two);
        var rows = await db.Current.QuerySql("SELECT id FROM items WHERE qty = 1 ORDER BY id", token).ToArrayAsync(token);
        await Assert.That(rows.Length).IsEqualTo(two);
        await Assert.That(rows[1]["id"]).IsEqualTo(two);
    }

    /// <summary>Detects a competing write while constructing a typed row.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ConcurrentTargetChangeIsRetained()
    {
        var db = new Database();
        _ = await db.WriteAsync(
            static async (transaction, token) =>
            {
                Table<int, int>? table = null;
                ValueTask<long> competing = default;
                var definition = new TableDefinition<int, int>("items", static row => row)
                    .WithColumn("id", static row => row)
                    .WithColumn("qty", static row => row)
                    .WithRowFactory(fields =>
                    {
                        competing = table!.InsertAsync([0], token);
                        return (int)fields["id"]!;
                    });
                table = transaction.Create(definition);
                const string action = "USING (id) WHEN NOT MATCHED THEN INSERT (id) VALUES (s.id)";
                await Assert.That(async () => await transaction.ExecuteSqlAsync($"{Prefix}{action}", token)).Throws<InvalidOperationException>();
                _ = await competing;
                await Assert.That(table.Current.Rows.ContainsKey(0)).IsTrue();
                await Assert.That(table.Current.Rows.ContainsKey(1)).IsFalse();
            },
            CancellationToken.None);
    }
}
