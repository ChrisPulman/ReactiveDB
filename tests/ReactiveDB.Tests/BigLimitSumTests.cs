// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks the digit budget only on completed BIGNUM sums.</summary>
public sealed class BigLimitSumTests
{
    /// <summary>Triple count.</summary>
    private const int TripleCount = 3;

    /// <summary>Rejects completed aggregates exceeding the configured budget.</summary>
    /// <param name="window">Window clause.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments(" OVER ()")]
    public async Task CompletedSumOverflows(string window)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("SET bignum_max_digits=3", CancellationToken.None);
        await Assert.ThrowsAsync<OverflowException>(async () =>
            _ = await database.Current.QuerySql($"SELECT SUM(v::BIGNUM){window} AS total FROM (VALUES (999),(1)) t(v)", CancellationToken.None).ToListAsync());
    }

    /// <summary>Allows oversized intermediate totals that cancel before publication.</summary>
    /// <param name="window">Window clause.</param>
    /// <returns>Completion.</returns>
    [Test]
    [Arguments("")]
    [Arguments(" OVER ()")]
    public async Task IntermediateTotalsCanCancel(string window)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("SET bignum_max_digits=3", CancellationToken.None);
        var rows = await database.Current.QuerySql($"SELECT (SUM(v::BIGNUM){window})::TEXT AS total FROM (VALUES (999),(999),(-999)) t(v)", CancellationToken.None).ToListAsync();
        await Assert.That(rows.Count).IsEqualTo(window.Length == 0 ? 1 : TripleCount);
        foreach (var row in rows)
        {
            await Assert.That(row["total"]).IsEqualTo("999");
        }
    }
}
