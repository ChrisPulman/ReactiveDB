// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies bounded BIGNUM evaluation and transactional atomicity.</summary>
public sealed class BigLimitTransactionTests
{
    /// <summary>Pair count.</summary>
    private const int PairCount = 2;

    /// <summary>Result column.</summary>
    private const string ResultColumn = "result";

    /// <summary>Queries in a write transaction honor the configured digit limit.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task TransactionQueryHonorsLimitAndTryCast()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("SET bignum_max_digits = 3", CancellationToken.None);
        _ = await db.WriteAsync(
            async (tx, ct) =>
            {
                var valid = await tx.QuerySql("SELECT '999'::BIGNUM::TEXT AS result", ct).SingleAsync(ct);
                await Assert.That(valid[ResultColumn]).IsEqualTo("999");
                var tolerant = await tx.QuerySql("SELECT TRY_CAST('1000' AS BIGNUM) AS result", ct).SingleAsync(ct);
                await Assert.That(tolerant[ResultColumn]).IsNull();
                _ = await Assert.That(async () => await tx.QuerySql("SELECT '999'::BIGNUM + 1 AS result", ct).ToArrayAsync(ct)).Throws<OverflowException>();
            },
            CancellationToken.None);
    }

    /// <summary>An overflowing statement discards every affected row.</summary>
    /// <param name="statement">The failing mutation.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("INSERT INTO bounded VALUES (3, '2'::BIGNUM), (4, '999'::BIGNUM + 1)")]
    [Arguments("UPDATE bounded SET value = value + 1")]
    [Arguments("UPDATE bounded SET value = value + 1 RETURNING value")]
    [Arguments("DELETE FROM bounded RETURNING value + 1")]
    public async Task OverflowRollsBackMutation(string statement)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("SET bignum_max_digits = 3", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("CREATE TABLE bounded (id INTEGER, value BIGNUM)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO bounded VALUES (1, '1'::BIGNUM), (2, '999'::BIGNUM)", CancellationToken.None);
        _ = await Assert.That(async () => await db.WriteAsync(
            async (tx, ct) =>
            {
                if (statement.Contains("RETURNING", StringComparison.Ordinal))
                {
                    _ = await tx.ExecuteReturningAsync(statement, ct);
                }
                else
                {
                    _ = await tx.ExecuteSqlAsync(statement, ct);
                }
            },
            CancellationToken.None)).Throws<OverflowException>();
        var rows = await db.Current.QuerySql("SELECT value::TEXT AS result FROM bounded ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(PairCount);
        await Assert.That(rows[0][ResultColumn]).IsEqualTo("1");
        await Assert.That(rows[1][ResultColumn]).IsEqualTo("999");
    }
}
