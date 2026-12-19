// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Tests conversions at the boundary between bound set operands.</summary>
public sealed class SetConversionTests
{
    /// <summary>Named columns retain null padding, labels and scale while converting only numeric cells.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ByName()
    {
        const string sql = "SELECT 1 AS n, 'x' AS label UNION ALL BY NAME SELECT 2 AS other, CAST(3 AS DECIMAL(10,2)) AS N";
        const int two = 2;
        const decimal three = 3M;
        await GroupingAssertions.CheckAsync(sql, [[1M, "x", null], [three, null, two]]);
    }

    /// <summary>Promotes direct table fields even if the wider input has no rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Tables()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE narrow (id INT)", token);
        _ = await db.ExecuteSqlAsync("CREATE TABLE wide (k BIGINT)", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO narrow VALUES (1), (NULL)", token);
        const string sql = "SELECT id AS key_id FROM narrow UNION ALL SELECT k FROM wide ORDER BY key_id NULLS LAST";
        var rows = await db.Current.QuerySql(sql, token).ToArrayAsync();
        await Assert.That(rows[0]["key_id"]).IsEqualTo(1L);
        await Assert.That(rows[1]["key_id"]).IsNull();
    }

    /// <summary>Leaves the second operand unevaluated when the first result satisfies the caller.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Streaming()
    {
        const string sql = "SELECT 1 AS n UNION ALL SELECT CAST('bad' AS BIGINT) AS n";
        using var query = new CancellationTokenSource();
        using var reader = new CancellationTokenSource();
        var stream = new Database().Current.QuerySql(sql, query.Token);
        var first = await stream.FirstAsync(reader.Token);
        await Assert.That(first["n"]).IsEqualTo(1L);
        await Assert.That(async () => await stream.ToArrayAsync(reader.Token)).Throws<FormatException>();
    }

    /// <summary>Applies widening before the multiset operations and retains declared null types.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Multisets()
    {
        await GroupingAssertions.CheckAsync("SELECT -1 AS x EXCEPT ALL SELECT CAST(2 AS BIGINT) AS y", [[-1L]]);
        await GroupingAssertions.CheckAsync("SELECT 1 AS x INTERSECT ALL SELECT CAST(1 AS BIGINT) AS y", [[1L]]);
        await GroupingAssertions.CheckAsync("SELECT NULL AS x UNION ALL SELECT 1 AS n", [[null], [1]]);
        await GroupingAssertions.CheckAsync("SELECT 1 AS x UNION ALL SELECT NULL AS n", [[1], [null]]);
    }

    /// <summary>Preserves the common declaration of direct and derived literal values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LiteralRows()
    {
        const long wide = 3_000_000_000;
        await GroupingAssertions.CheckAsync("VALUES (1), (NULL), (3000000000) UNION ALL SELECT 0", [[1L], [null], [wide], [0L]]);
        await GroupingAssertions.CheckAsync("SELECT k FROM (VALUES (1)) t(k) UNION ALL SELECT i FROM range(1) t(i)", [[1L], [0L]]);
    }

    /// <summary>Links independent reader and statement cancellation through a renamed projection.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RenamedProjection()
    {
        using var statement = new CancellationTokenSource();
        using var reader = new CancellationTokenSource();
        const string sql = "SELECT CAST(0 AS BIGINT) AS n UNION ALL SELECT 1 AS different";
        var query = new Database().Current.QuerySql(sql, statement.Token);
        var rows = await query.ToArrayAsync(reader.Token);
        await Assert.That(rows[1]["n"]).IsEqualTo(1L);
        await statement.CancelAsync();
        await Assert.That(async () => await query.ToArrayAsync(reader.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Widens fixed-width unsigned literal inputs with signed rows.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task UnsignedValues()
    {
        const string sql = "VALUES (CAST(1 AS UINTEGER)), (NULL), (-1)";
        await GroupingAssertions.CheckAsync(sql, [[1L], [null], [-1L]]);
    }

    /// <summary>Rejects mixed values outside the supported fixed-point precision.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LiteralOverflow()
    {
        const string sql = "VALUES (10), (0.00000000000000000000000000000000000001)";
        await Assert.That(static () => new Database().Current.QuerySql(sql, CancellationToken.None)).Throws<OverflowException>();
    }

    /// <summary>Fails explicitly when a capped fixed-point declaration cannot hold the integer.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task Overflow()
    {
        const string sql = "SELECT CAST(1000000000 AS BIGINT) AS x UNION ALL SELECT CAST(0 AS DECIMAL(38,30)) AS x";
        var rows = new Database().Current.QuerySql(sql, CancellationToken.None);
        await Assert.That(async () => await rows.ToArrayAsync()).Throws<OverflowException>();
    }
}
