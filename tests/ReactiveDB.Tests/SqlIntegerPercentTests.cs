// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies exact percentage limits on complete query results.</summary>
public sealed class SqlIntegerPercentTests
{
    /// <summary>Long decimal tokens must not round across an integer row boundary.</summary>
    /// <param name="limit">Decimal percentage token.</param>
    /// <param name="count">Expected result cardinality.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("49.999999999999999999999999999999999999", 1)]
    [Arguments("50.000000000000000000000000000000000001", 2)]
    [Arguments("99.999999999999999999999999999999999999", 3)]
    [Arguments("00100.000", 4)]
    [Arguments(".000000000000000000000000000000000001", 0)]
    [Arguments("25.", 1)]
    [Arguments(".00", 0)]
    public async Task ExactFraction(string limit, int count)
    {
        var sql = $"SELECT i FROM range(4) t(i) LIMIT {limit}%";
        var actual = await new Database().Current.QuerySql(sql, CancellationToken.None).CountAsync();
        await Assert.That(actual).IsEqualTo(count);
    }

    /// <summary>Unsupported digit forms and percentages outside the range fail before reading data.</summary>
    /// <param name="limit">Invalid token.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("100.000000000000000000000000000000000001")]
    [Arguments("999999999999999999999999999999999999")]
    [Arguments("1.١")]
    public async Task InvalidToken(string limit)
    {
        var sql = $"SELECT i FROM range(4) t(i) LIMIT {limit}%";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).CountAsync()).Throws<FormatException>();
    }

    /// <summary>Rejects conflicting page modes and counts outside the supported range.</summary>
    /// <param name="clause">Invalid pagination clause.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("LIMIT 50% FETCH FIRST 1 ROW ONLY")]
    [Arguments("LIMIT 50% OFFSET 2147483648")]
    public async Task InvalidPagination(string clause)
    {
        var sql = $"SELECT i FROM range(4) t(i) {clause}";
        await Assert.That(async () => await new Database().Current.QuerySql(sql, CancellationToken.None).CountAsync()).Throws<FormatException>();
    }

    /// <summary>Repeated device keys spanning batches count only once.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task DistinctAcrossBatches()
    {
        const int rows = 4097;
        var database = await SqlVectorizedFixture.CreateAsync(rows);
        const string sql = "SELECT DISTINCT g FROM t LIMIT 66.666666666666666666666666666666666667% OFFSET 1";
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, "scan, distinct, projection");
        await Assert.That(actual).IsEqualTo("g=Int64:1;\ng=Int64:2;\n");
    }

    /// <summary>Computes the page size from distinct rows before skipping the offset.</summary>
    /// <param name="sql">Source query and percentage.</param>
    /// <param name="plan">Expected physical operators.</param>
    /// <param name="expected">Rendered page.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT DISTINCT k FROM t LIMIT 50% OFFSET 1", "scan, distinct, projection", "k=Int32:2;\nk=:;\n")]
    [Arguments("SELECT DISTINCT ON (k) v FROM t WHERE v > 0 LIMIT 50% OFFSET 1", "scan, filter, distinct, projection", "v=Int32:5;\nv=Int32:6;\n")]
    [Arguments("SELECT DISTINCT k + 1 AS x FROM t LIMIT 49.999999999999999999999999999999%", "scan, distinct, computed projection", "x=Int32:2;\n")]
    [Arguments("SELECT DISTINCT ON (k) v FROM t ORDER BY v DESC LIMIT 50% OFFSET 1", "scan, distinct, sort, projection", "v=Int32:6;\nv=Int32:5;\n")]
    [Arguments("SELECT v + 1 AS x FROM t WHERE v > 1 LIMIT 50% OFFSET 4", "scan, filter, computed projection", "x=Int32:7;\nx=Int32:8;\n")]
    public async Task PercentageAfterDistinct(string sql, string plan, string expected)
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (k INTEGER, v INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO t VALUES (1,1),(1,2),(1,3),(1,4),(2,5),(NULL,6),(3,7)", CancellationToken.None);
        var actual = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, plan);
        await Assert.That(actual).IsEqualTo(expected);
    }
}
