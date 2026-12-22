// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks nullable Boolean projection ownership and vector execution.</summary>
public sealed class BooleanProjectionTests
{
    /// <summary>Rows spanning two complete batches and a tail.</summary>
    private const int RowCount = (SqlVectorizedScan.Capacity * 2) + 1;

    /// <summary>Period of true, false and null input values.</summary>
    private const int Period = 3;

    /// <summary>Compares direct, aliased and wildcard Boolean projections including every null position.</summary>
    /// <param name="projection">Selected columns.</param>
    /// <param name="column">Boolean output name.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("flag", "flag")]
    [Arguments("flag AS enabled", "enabled")]
    [Arguments("*", "flag")]
    public async Task NullableProjectionAcrossBatches(string projection, string column)
    {
        var db = await CreateAsync();
        var sql = $"SELECT {projection} FROM t";
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, "scan, projection");
        var retained = await db.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        _ = await db.Current.QuerySql("SELECT flag FROM t", CancellationToken.None).ToArrayAsync();
        await Assert.That(retained.Length).IsEqualTo(RowCount);
        for (var index = 0; index < retained.Length; index++)
        {
            var value = retained[index][column];
            if (index % Period == 0)
            {
                await Assert.That(value).IsNull();
            }
            else
            {
                await Assert.That(value).IsTypeOf<bool>();
                await Assert.That(value).IsEqualTo((uint)index % Period == 1);
            }
        }
    }

    /// <summary>Late materialization preserves Boolean types and nulls after an ordered offset page.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task OrderedLimitOffset()
    {
        const int pageSize = 7;
        const int offset = SqlVectorizedScan.Capacity - 1;
        var db = await CreateAsync();
        var sql = $"SELECT flag AS enabled FROM t ORDER BY id DESC LIMIT {pageSize} OFFSET {offset}";
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, "scan, top n, projection");
        var rows = await db.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(pageSize);
        for (var index = 0; index < rows.Length; index++)
        {
            var original = RowCount - 1 - offset - index;
            object? expected = original % Period == 0 ? null : (uint)original % Period == 1;
            await Assert.That(rows[index]["enabled"]).IsEqualTo(expected);
        }
    }

    /// <summary>Cancellation at a batch boundary releases projection state and permits reuse.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CancellationPermitsReuse()
    {
        var db = await CreateAsync();
        const string sql = "SELECT flag FROM t";
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, "scan, projection");
        using var cancellation = new CancellationTokenSource();
        await using (var cursor = db.Current.QuerySql(sql, cancellation.Token).GetAsyncEnumerator())
        {
            for (var index = 0; index < SqlVectorizedScan.Capacity; index++)
            {
                await Assert.That(await cursor.MoveNextAsync()).IsTrue();
            }

            await cancellation.CancelAsync();
            await Assert.That(async () => await cursor.MoveNextAsync()).Throws<OperationCanceledException>();
        }

        var rows = await db.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[0]["flag"]).IsNull();
    }

    /// <summary>Creates a physical nullable Boolean input.</summary>
    /// <returns>The populated database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id BIGINT, flag BOOLEAN)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync($"INSERT INTO t SELECT i, CASE WHEN i % 3 = 0 THEN NULL ELSE i % 3 = 1 END FROM range({RowCount}) r(i)", CancellationToken.None);
        return db;
    }
}
