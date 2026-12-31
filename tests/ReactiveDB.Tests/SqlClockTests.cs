// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies clock scope across SQL reads and writes.</summary>
public sealed class SqlClockTests
{
    /// <summary>Checks all aliases, nested inputs and repeated enumeration.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Statement()
    {
        const string sql = "WITH q AS (SELECT now() AS n) SELECT n, current_timestamp AS ts, localtimestamp AS lt, transaction_timestamp() AS tx, "
            + "get_current_timestamp() AS gt, current_date AS d, today() AS td, localtime AS tm, current_time AS ct, get_current_time() AS g FROM q";
        var rows = new Database().Current.QuerySql(sql, CancellationToken.None);
        var first = await rows.SingleAsync();
        var instant = (DateTime)first["n"]!;
        await Assert.That(instant.Kind).IsEqualTo(DateTimeKind.Utc);
        foreach (var field in new[] { "ts", "lt", "tx", "gt" })
        {
            await Assert.That(first[field]).IsEqualTo(instant);
        }

        await Assert.That(first["d"]).IsEqualTo(DateOnly.FromDateTime(instant));
        await Assert.That(first["td"]).IsEqualTo(first["d"]);
        await Assert.That(first["tm"]).IsEqualTo(TimeOnly.FromDateTime(instant));
        await Assert.That(first["ct"]).IsEqualTo(first["tm"]);
        await Assert.That(first["g"]).IsEqualTo(first["tm"]);
        await Assert.That((await rows.SingleAsync())["n"]).IsEqualTo(instant);
    }

    /// <summary>Verifies direct inserts, updates, returning clauses and reads share the transaction start.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Transaction()
    {
        var db = new Database();
        _ = await db.WriteAsync(
            static async (tx, token) =>
            {
                _ = await tx.ExecuteSqlAsync("CREATE TABLE events (id INTEGER PRIMARY KEY, stamp TIMESTAMP)", token);
                var row = await tx.QuerySql("VALUES (now(), get_current_timestamp())", token).SingleAsync(token);
                var started = System.Diagnostics.Stopwatch.GetTimestamp();
                var instant = row["col0"];
                var inserted = await tx.ExecuteReturningAsync("INSERT INTO events VALUES (1, current_timestamp) RETURNING stamp, now() AS t", token);
                await Assert.That(inserted[0]["stamp"]).IsEqualTo(instant);
                await Assert.That(inserted[0]["t"]).IsEqualTo(instant);
                _ = await tx.ExecuteSqlAsync("UPDATE events SET stamp = transaction_timestamp() WHERE stamp = now()", token);
                _ = await tx.ExecuteSqlAsync("INSERT INTO events VALUES (1, NULL) ON CONFLICT (id) DO UPDATE SET stamp = now()", token);
                var result = await tx.QuerySql("SELECT stamp, now() AS t, get_current_timestamp() AS clock, transaction_timestamp() AS origin FROM events", token).SingleAsync(token);
                await Assert.That(System.Diagnostics.Stopwatch.GetElapsedTime(started)).IsGreaterThan(TimeSpan.Zero);
                await Assert.That(row["col1"]).IsEqualTo(instant);
                await Assert.That(result["clock"]).IsEqualTo(instant);
                await Assert.That(result["origin"]).IsEqualTo(instant);
                await Assert.That(result["stamp"]).IsEqualTo(instant);
                await Assert.That(result["t"]).IsEqualTo(instant);
            },
            CancellationToken.None);
    }

    /// <summary>Shares one instant across the rows in an asynchronous input.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task MappedStream()
    {
        const int size = 2;
        var input = Enumerable.Range(1, size).ToAsyncEnumerable();
        var columns = new Dictionary<string, Func<int, object?>> { ["id"] = static value => value };
        var rows = await input.QuerySql("SELECT *, now() AS t FROM events", columns).ToArrayAsync();
        await Assert.That(rows[0].Count).IsEqualTo(size);
        await Assert.That(rows[0]["t"]).IsEqualTo(rows[1]["t"]);
    }

    /// <summary>Leaves quoted text alone and rejects arguments.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task Syntax()
    {
        await GroupingAssertions.CheckAsync("SELECT 'current_timestamp', 'now()'", [["current_timestamp", "now()"]]);
        await Assert.That(static async () => await new Database().Current.QuerySql("SELECT now(1)", CancellationToken.None).ToArrayAsync()).Throws<FormatException>();
    }
}
