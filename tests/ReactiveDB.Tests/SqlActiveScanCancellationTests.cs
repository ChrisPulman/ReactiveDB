// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks cancellation after a SQL scan has already yielded rows.</summary>
public sealed class SqlActiveScanCancellationTests
{
    /// <summary>Number of rows in the test table.</summary>
    private const int RowCount = 2048;

    /// <summary>Number of rows consumed before cancellation.</summary>
    private const int PrefixCount = 8;

    /// <summary>Both cancellation tokens interrupt sequential and duplicate-index scans.</summary>
    /// <param name="indexed">Whether to scan a duplicate lookup index.</param>
    /// <param name="producer">Whether to cancel the query token rather than the enumerator token.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task CancelsAfterPrefix(bool indexed, bool producer)
    {
        var db = new Database();
        var none = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INTEGER PRIMARY KEY, category INTEGER)", none);
        _ = await db.ExecuteSqlAsync($"INSERT INTO items SELECT i, 1 FROM range({RowCount}) t(i)", none);
        _ = await db.ExecuteSqlAsync("CREATE INDEX items_category ON items(category)", none);
        var snapshot = db.Current;
        var sql = indexed ? "SELECT id, category FROM items WHERE category = 1" : "SELECT id, category FROM items";
        var plan = await snapshot.QuerySql($"EXPLAIN {sql}", none).ToArrayAsync();
        var expectedScan = indexed ? "lookup index" : "sequential";
        await Assert.That(Array.Exists(plan, row => Equals(row["explain_key"], "scan") && Equals(row["explain_value"], expectedScan))).IsTrue();
        var expected = await snapshot.QuerySql(sql, none).ToArrayAsync();
        await Assert.That(expected.Length).IsEqualTo(RowCount);
        using var queryToken = new CancellationTokenSource();
        using var enumeratorToken = new CancellationTokenSource();
        var rows = snapshot.QuerySql(sql, queryToken.Token);
        var prefix = new List<IReadOnlyDictionary<string, object?>>();
        await using (var cursor = rows.GetAsyncEnumerator(enumeratorToken.Token))
        {
            for (var index = 0; index < PrefixCount; index++)
            {
                await Assert.That(await cursor.MoveNextAsync()).IsTrue();
                prefix.Add(cursor.Current);
                await Assert.That(cursor.Current["id"]).IsEqualTo(expected[index]["id"]);
                await Assert.That(cursor.Current["category"]).IsEqualTo(1);
            }

            await (producer ? queryToken : enumeratorToken).CancelAsync();
            await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
        }

        await Assert.That(prefix.Count).IsEqualTo(PrefixCount);
        var fresh = await snapshot.QuerySql(sql, none).ToArrayAsync();
        await Assert.That(fresh.Length).IsEqualTo(RowCount);
        _ = await db.ExecuteSqlAsync("UPDATE items SET category = 2 WHERE category = 1", none);
        var changed = await db.Current.QuerySql("SELECT id FROM items WHERE category = 2", none).ToArrayAsync();
        await Assert.That(changed.Length).IsEqualTo(RowCount);
        for (var index = 0; index < PrefixCount; index++)
        {
            await Assert.That(prefix[index]["id"]).IsEqualTo(expected[index]["id"]);
            await Assert.That(fresh[index]["id"]).IsEqualTo(expected[index]["id"]);
            await Assert.That(prefix[index]["category"]).IsEqualTo(1);
        }
    }
}
