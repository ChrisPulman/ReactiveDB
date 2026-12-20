// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies name matching for merge shorthand independently of source order.</summary>
public sealed class SqlMergeShorthandTests
{
    /// <summary>Target with an omitted-column default.</summary>
    private const string CreateItems = "CREATE TABLE items (id INT PRIMARY KEY, qty INT DEFAULT 1)";

    /// <summary>Maps reordered columns by name unless position is requested.</summary>
    /// <param name="mode">Explicit or implicit alignment.</param>
    /// <param name="expected">Expected selected value.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("", 2)]
    [Arguments(" BY NAME", 2)]
    [Arguments(" BY POSITION", 1)]
    public async Task ReorderedUpdate(string mode, int expected)
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(CreateItems, token);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1, 1)", token);
        var rows = await db.ExecuteReturningAsync($"MERGE INTO items t USING (VALUES (2, 1)) s(qty, id) ON t.id = s.id WHEN MATCHED THEN UPDATE{mode} RETURNING qty", token);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0]["qty"]).IsEqualTo(expected);
        var stored = await db.Current.QuerySql("SELECT qty FROM items", token).ToArrayAsync(token);
        await Assert.That(stored[0]["qty"]).IsEqualTo(expected);
    }

    /// <summary>Preserves explicit positional inserts while matching bare inserts by name.</summary>
    /// <param name="mode">Explicit or implicit alignment.</param>
    /// <param name="expected">Expected inserted identity.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("", 1)]
    [Arguments(" BY NAME", 1)]
    [Arguments(" BY POSITION", 2)]
    public async Task ReorderedInsert(string mode, int expected)
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(CreateItems, token);
        var rows = await db.ExecuteReturningAsync($"MERGE INTO items t USING (VALUES (2, 1)) s(qty, id) ON t.id = s.id WHEN NOT MATCHED THEN INSERT{mode} RETURNING id", token);
        await Assert.That(rows.Count).IsEqualTo(1);
        await Assert.That(rows[0]["id"]).IsEqualTo(expected);
    }

    /// <summary>Omitted update fields retain their value and omitted insert fields use defaults.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PartialShorthandUsesOrdinaryDefaults()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(CreateItems, token);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1, 2)", token);
        const string sql = "MERGE INTO items t USING (VALUES (1), (2)) s(id) ON t.id = s.id WHEN MATCHED THEN UPDATE WHEN NOT MATCHED THEN INSERT RETURNING id, qty";
        var rows = await db.ExecuteReturningAsync(sql, token);
        const int two = 2;
        await Assert.That(rows.Count).IsEqualTo(two);
        var stored = await db.Current.QuerySql("SELECT qty FROM items ORDER BY id", token).ToArrayAsync(token);
        await Assert.That(stored[0]["qty"]).IsEqualTo(two);
        await Assert.That(stored[1]["qty"]).IsEqualTo(1);
    }

    /// <summary>Rejects unknown names during binding even for an empty source.</summary>
    /// <param name="action">Shorthand action.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("WHEN MATCHED THEN UPDATE")]
    [Arguments("WHEN NOT MATCHED THEN INSERT")]
    public async Task UnknownSourceColumnFailsBeforeEnumeration(string action)
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INT PRIMARY KEY, qty INT)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1, 1)", token);
        var sql = $"MERGE INTO items t USING (SELECT 1 AS unknown WHERE false) s ON true {action}";
        await Assert.That(async () => await db.ExecuteSqlAsync(sql, token)).Throws<FormatException>();
        await Assert.That(await db.Current.QuerySql("SELECT * FROM items", token).CountAsync(token)).IsEqualTo(1);
    }

    /// <summary>Explicit value lists retain positional expression mapping.</summary>
    /// <param name="action">Explicit insertion form.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("INSERT VALUES (s.id, s.qty)")]
    [Arguments("INSERT (id, qty) VALUES (s.id, s.qty)")]
    public async Task ExplicitValuesKeepTheirMapping(string action)
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INT PRIMARY KEY, qty INT)", token);
        var rows = await db.ExecuteReturningAsync($"MERGE INTO items t USING (VALUES (2, 1)) s(qty, id) ON t.id = s.id WHEN NOT MATCHED THEN {action} RETURNING id, qty", token);
        const int two = 2;
        await Assert.That(rows[0]["id"]).IsEqualTo(1);
        await Assert.That(rows[0]["qty"]).IsEqualTo(two);
    }
}
