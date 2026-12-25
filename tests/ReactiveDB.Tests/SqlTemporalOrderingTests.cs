// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks temporal projection, ordering and output deduplication across SQL execution modes.</summary>
public sealed class SqlTemporalOrderingTests
{
    /// <summary>Checks full sorting, bounded sorting and tied secondary temporal keys over batch boundaries.</summary>
    /// <param name="sql">Projection and ordering query.</param>
    /// <param name="plan">Expected batch operators.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT d, stamp FROM moments", "scan, projection")]
    [Arguments("SELECT id, d FROM moments ORDER BY d ASC NULLS FIRST, id DESC", "scan, sort, projection")]
    [Arguments("SELECT id, stamp FROM moments ORDER BY stamp DESC NULLS LAST, id", "scan, sort, projection")]
    [Arguments("SELECT id, d FROM moments ORDER BY d DESC NULLS LAST, id LIMIT 31 OFFSET 2040", "scan, top n, projection")]
    [Arguments("SELECT id, stamp FROM moments ORDER BY stamp ASC NULLS FIRST, id DESC LIMIT 23 OFFSET 7", "scan, top n, projection")]
    [Arguments("SELECT id, d, stamp FROM moments ORDER BY grp, d ASC NULLS LAST, stamp DESC NULLS FIRST, id", "scan, sort, projection")]
    [Arguments("SELECT id, d, stamp FROM moments ORDER BY grp DESC, stamp ASC NULLS FIRST, d DESC NULLS LAST, id DESC LIMIT 37 OFFSET 2039", "scan, top n, projection")]
    [Arguments("SELECT id FROM moments ORDER BY grp, stamp ASC NULLS FIRST FETCH FIRST 1 ROW WITH TIES", "scan, sort, projection")]
    [Arguments("SELECT id FROM moments ORDER BY grp, d DESC NULLS LAST FETCH FIRST 1 ROW WITH TIES", "scan, sort, projection")]
    public async Task TemporalOrderingMatchesRowEngine(string sql, string plan)
    {
        var db = await CreateAsync();
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, plan);
        await Assert.That(result.StartsWith('!')).IsFalse();
    }

    /// <summary>Checks repeated dates, timestamps, infinities and nulls deduplicate without changing output types.</summary>
    /// <param name="columns">Distinct temporal projection.</param>
    /// <param name="expectedCount">Number of unique projected rows.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("d", 6)]
    [Arguments("stamp", 6)]
    [Arguments("d, stamp", 36)]
    public async Task TemporalDistinctMatchesRowEngine(string columns, int expectedCount)
    {
        var db = await CreateAsync();
        var sql = $"SELECT DISTINCT {columns} FROM moments";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, "scan, distinct, projection");
        await Assert.That(result.StartsWith('!')).IsFalse();
        var rows = await db.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(expectedCount);
    }

    /// <summary>Creates two full batches and a tail with repeated temporal keys and exact pre-epoch fractions.</summary>
    /// <returns>Populated database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE moments (id INTEGER, grp INTEGER, d DATE, stamp TIMESTAMP)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO moments SELECT i, i % 3, "
            + "CASE i % 6 WHEN 0 THEN NULL WHEN 1 THEN DATE '-infinity' WHEN 2 THEN DATE '1969-12-31' "
            + "WHEN 3 THEN DATE '1970-01-01' WHEN 4 THEN DATE '2000-02-29' ELSE DATE 'infinity' END, "
            + "CASE (i // 6) % 6 WHEN 0 THEN NULL WHEN 1 THEN TIMESTAMP '-infinity' WHEN 2 THEN TIMESTAMP '1969-12-31 23:59:59.999999' "
            + "WHEN 3 THEN TIMESTAMP '1970-01-01 00:00:00' WHEN 4 THEN TIMESTAMP '2000-02-29 12:34:56.123456' ELSE TIMESTAMP 'infinity' END "
            + "FROM range(4099) r(i)",
            CancellationToken.None);
        return db;
    }
}
