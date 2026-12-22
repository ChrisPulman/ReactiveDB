// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks statement rollback when recursive writes exceed their row limit.</summary>
public sealed class RecursiveLimitRollbackTests
{
    /// <summary>Later value.</summary>
    private const int LaterValue = 20;

    /// <summary>Initial value.</summary>
    private const int InitialValue = 10;

    /// <summary>Committed count.</summary>
    private const int CommittedCount = 2;

    /// <summary>A failed recursive insert preserves earlier writes and permits later writes.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task RowLimitFailureRollsBackOnlyStatement()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE items (id INT PRIMARY KEY)", CancellationToken.None);
        _ = await db.WriteAsync(
            static async (tx, token) =>
            {
                _ = await tx.ExecuteSqlAsync("SET recursive_max_rows = 2", token);
                _ = await tx.ExecuteSqlAsync("INSERT INTO items VALUES (10)", token);
                const string insert = "WITH RECURSIVE numbers(n) AS (SELECT 1 UNION ALL SELECT n + 1 FROM numbers WHERE n < 3) "
                    + "INSERT INTO items SELECT n FROM numbers";
                await Assert.That(async () => await tx.ExecuteSqlAsync(insert, token)).Throws<InvalidOperationException>();
                var local = await tx.QuerySql("SELECT id FROM items ORDER BY id", token).ToArrayAsync(token);
                await Assert.That(local.Length).IsEqualTo(1);
                await Assert.That(local[0]["id"]).IsEqualTo(InitialValue);
                _ = await tx.ExecuteSqlAsync("INSERT INTO items VALUES (20)", token);
            },
            CancellationToken.None);
        var rows = await db.Current.QuerySql("SELECT id FROM items ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(CommittedCount);
        await Assert.That(rows[0]["id"]).IsEqualTo(InitialValue);
        await Assert.That(rows[1]["id"]).IsEqualTo(LaterValue);
    }
}
