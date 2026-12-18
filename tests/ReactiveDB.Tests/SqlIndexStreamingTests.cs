// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies constant-list index candidates against sequential evaluation.</summary>
public sealed class SqlIndexStreamingTests
{
    /// <summary>Two-column fixture table.</summary>
    private const string CreateItems = "CREATE TABLE items (id INTEGER PRIMARY KEY, code INTEGER)";

    /// <summary>Queries whose predicate selects the multi-group lookup path.</summary>
    private static readonly string[] Probes =
    [
        "SELECT id FROM items WHERE code IN (1, 2, 2, 1.0, NULL, 99) ORDER BY id",
        "SELECT id, code FROM items WHERE code IN (2, 1, 3, 2) ORDER BY code DESC, id LIMIT 7 OFFSET 3",
        "SELECT COUNT(*) AS n, COUNT(DISTINCT id) AS d, SUM(id) AS s FROM items WHERE code IN (3, 1, 1, NULL)",
        "SELECT id FROM items WHERE code IN (1, 2, 3) ORDER BY id DESC LIMIT 5",
    ];

    /// <summary>Unknown list columns retain ordinary binding errors.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task UnknownColumn()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INTEGER PRIMARY KEY)", CancellationToken.None);
        await Assert.That(async () => await db.Current.QuerySql("SELECT id FROM items WHERE missing IN (1)", CancellationToken.None).ToArrayAsync()).Throws<Exception>();
    }

    /// <summary>Incompatible constants preserve comparison errors after indexing.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task IncompatibleConstants()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync(CreateItems, token);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1,10)", token);
        const string query = "SELECT id FROM items WHERE code IN ('bad')";
        await Assert.That(async () => await db.Current.QuerySql(query, token).ToArrayAsync()).Throws<InvalidOperationException>();
        _ = await db.ExecuteSqlAsync("CREATE INDEX streaming_codes ON items(code)", token);
        await Assert.That(async () => await db.Current.QuerySql(query, token).ToArrayAsync()).Throws<InvalidOperationException>();
    }

    /// <summary>Compares ordered results with and without secondary indexes.</summary>
    /// <param name="predicate">Predicate under test.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("id IN (3,1,1,NULL,99)")]
    [Arguments("code IN (20,10,10,NULL,99)")]
    [Arguments("name IN ('c','a','a',NULL,'missing')")]
    [Arguments("code IN (NULL)")]
    [Arguments("code IN (99)")]
    [Arguments("code IN (10,20,10.0,99)")]
    [Arguments("code IN (99,10,10,99)")]
    [Arguments("code IN (99,20,10,20)")]
    [Arguments("code IN (10) AND id > 1")]
    [Arguments("code IN (10) OR id = 3")]
    [Arguments("code IN (10.2)")]
    [Arguments("other IN (1,2)")]
    public async Task MatchesScan(string predicate)
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INTEGER PRIMARY KEY, code INTEGER, name VARCHAR, other INTEGER)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1,10,'a',1),(2,10,'b',2),(3,20,'c',3),(4,NULL,NULL,NULL)", token);
        var query = $"SELECT id FROM items WHERE {predicate} ORDER BY id";
        var expected = await db.Current.QuerySql(query, token).ToArrayAsync();
        _ = await db.ExecuteSqlAsync("CREATE UNIQUE INDEX pairs ON items(name, code)", token);
        _ = await db.ExecuteSqlAsync("CREATE INDEX groups ON items(other, code)", token);
        _ = await db.ExecuteSqlAsync("CREATE INDEX streaming_codes ON items(code)", token);
        _ = await db.ExecuteSqlAsync("CREATE UNIQUE INDEX names ON items(name)", token);
        var actual = await db.Current.QuerySql(query, token).ToArrayAsync();
        await Assert.That(actual.Length).IsEqualTo(expected.Length);
        for (var index = 0; index < actual.Length; index++)
        {
            await Assert.That(actual[index]["id"]).IsEqualTo(expected[index]["id"]);
        }
    }

    /// <summary>Stops grouped probes early and checks cancellation between owners.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task EarlyStop()
    {
        var db = new Database();
        using var cancellation = new CancellationTokenSource();
        var token = cancellation.Token;
        _ = await db.ExecuteSqlAsync(CreateItems, token);
        _ = await db.ExecuteSqlAsync("INSERT INTO items VALUES (1,10),(2,10),(3,20)", token);
        _ = await db.ExecuteSqlAsync("CREATE INDEX early_codes ON items(code)", token);
        const string query = "SELECT id FROM items WHERE code IN (10,20)";
        await Assert.That(await db.Current.QuerySql($"{query} LIMIT 1", token).CountAsync()).IsEqualTo(1);
        await using var reader = db.Current.QuerySql(query, token).GetAsyncEnumerator(token);
        await Assert.That(await reader.MoveNextAsync()).IsTrue();
        await cancellation.CancelAsync();
        await Assert.That(async () => await reader.MoveNextAsync()).Throws<OperationCanceledException>();
        await Assert.That(async () => await db.Current.QuerySql($"{query} ORDER BY id LIMIT 1", token).ToArrayAsync()).Throws<OperationCanceledException>();
    }

    /// <summary>Compares indexed multi-group probes with an unindexed copy across writes and snapshots.</summary>
    /// <param name="distribution">Indexed column expression over i.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("i % 8")]
    [Arguments("CASE WHEN i < 200 THEN 1 ELSE i % 8 END")]
    [Arguments("CASE WHEN i % 5 = 0 THEN NULL ELSE i % 4 END")]
    public async Task MatchesReferenceAcrossWrites(string distribution)
    {
        var token = CancellationToken.None;
        var indexed = new Database();
        var reference = new Database();
        foreach (var db in new[] { indexed, reference })
        {
            _ = await db.ExecuteSqlAsync(CreateItems, token);
            _ = await db.ExecuteSqlAsync($"INSERT INTO items SELECT i, {distribution} FROM range(256) t(i)", token);
        }

        _ = await indexed.ExecuteSqlAsync("CREATE INDEX by_code ON items(code)", token);
        var plan = await indexed.Current.QuerySql($"EXPLAIN {Probes[0]}", token).ToArrayAsync(token);
        await Assert.That(Array.Exists(plan, static row => Equals(row["explain_value"], "lookup index IN"))).IsTrue();
        var captured = indexed.Current;
        var original = await ReadAllAsync(captured, token);
        await Assert.That(original).IsEquivalentTo(await ReadAllAsync(reference.Current, token), TUnit.Assertions.Enums.CollectionOrdering.Matching);

        foreach (var write in new[]
        {
            "UPDATE items SET code = 2 WHERE code = 1 AND id % 3 = 0",
            "UPDATE items SET code = 1 WHERE code = 3 AND id % 2 = 0",
            "UPDATE items SET code = NULL WHERE code = 2 AND id % 7 = 0",
            "UPDATE items SET code = 3 WHERE code IS NULL AND id % 2 = 1",
            "DELETE FROM items WHERE id % 11 = 0",
            "INSERT INTO items VALUES (1000, 1), (1001, NULL), (1002, 2)",
        })
        {
            _ = await indexed.ExecuteSqlAsync(write, token);
            _ = await reference.ExecuteSqlAsync(write, token);
            await Assert.That(await ReadAllAsync(indexed.Current, token)).IsEquivalentTo(await ReadAllAsync(reference.Current, token), TUnit.Assertions.Enums.CollectionOrdering.Matching);
        }

        await Assert.That(await ReadAllAsync(captured, token)).IsEquivalentTo(original, TUnit.Assertions.Enums.CollectionOrdering.Matching);
    }

    /// <summary>Formats the result of every probe as ordered text.</summary>
    /// <param name="snapshot">Database version.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>One line per row with a probe prefix.</returns>
    private static async Task<List<string>> ReadAllAsync(DatabaseSnapshot snapshot, CancellationToken token)
    {
        var lines = new List<string>();
        for (var probe = 0; probe < Probes.Length; probe++)
        {
            await foreach (var row in snapshot.QuerySql(Probes[probe], token).WithCancellation(token))
            {
                var cells = new List<string>();
                foreach (var pair in row)
                {
                    cells.Add($"{pair.Key}={pair.Value}");
                }

                lines.Add($"{probe}:{string.Join(',', cells)}");
            }
        }

        return lines;
    }
}
