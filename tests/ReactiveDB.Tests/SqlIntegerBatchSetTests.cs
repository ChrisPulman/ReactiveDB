// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks integer arithmetic projections used as UNION ALL operands.</summary>
public sealed class SqlIntegerBatchSetTests
{
    /// <summary>Rows spanning two full batches and a tail.</summary>
    private const int RecordCount = 4099;

    /// <summary>Number of rows returned by the two set operands.</summary>
    private const int ExpectedCount = 4;

    /// <summary>Expected first operand x.</summary>
    private const long FirstX = 3L;

    /// <summary>Expected first operand y.</summary>
    private const long FirstY = 7L;

    /// <summary>Expected first operand z.</summary>
    private const double FirstZ = 4D;

    /// <summary>Expected second operand x.</summary>
    private const long SecondX = 9L;

    /// <summary>Expected second operand y.</summary>
    private const long SecondY = 2L;

    /// <summary>Expected second operand z.</summary>
    private const double SecondZ = 1.5D;

    /// <summary>Compares operand order, arithmetic and positional type promotion across execution paths.</summary>
    /// <param name="sql">Set query with integer arithmetic.</param>
    /// <param name="operators">Expected lowering for the first operand.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("SELECT a + 1 AS x FROM t UNION ALL SELECT b FROM t", "scan, computed projection")]
    [Arguments("SELECT b AS x FROM t UNION ALL SELECT a + 1 FROM t", "scan, projection")]
    [Arguments("SELECT a - 2 AS x FROM t UNION ALL SELECT g FROM t", "scan, computed projection")]
    [Arguments("SELECT g AS x FROM t UNION ALL SELECT 2 - a FROM t", "scan, projection")]
    [Arguments("SELECT a * 2 AS x FROM t UNION ALL SELECT d FROM t", "scan, computed projection")]
    [Arguments("SELECT d AS x FROM t UNION ALL SELECT 2 * a FROM t", "scan, projection")]
    [Arguments("SELECT b + 0 AS x, a - g AS y, a * 2 AS z FROM t UNION ALL SELECT a, g, b FROM t", "scan, computed projection")]
    [Arguments("SELECT a AS x, g AS y, b AS z FROM t UNION ALL SELECT b - b, g + a, b * 0 FROM t", "scan, projection")]
    public async Task UnionAllMatchesRowEngine(string sql, string operators)
    {
        var db = await SqlVectorizedFixture.CreateAsync(RecordCount);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, operators);
        await Assert.That(result.StartsWith('!')).IsFalse();
    }

    /// <summary>Preserves nullable BIGINT values and promotes results by output position.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task UnionAllPreservesNullsAndPromotesMixedColumns()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (a INTEGER, b BIGINT, d DOUBLE)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (2, 9, 1.5), (NULL, NULL, NULL)", CancellationToken.None);
        const string sql = "SELECT a + 1 AS x, b - a AS y, a * 2 AS z FROM t UNION ALL SELECT b, a, d FROM t";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, "scan, computed projection");
        await Assert.That(result.StartsWith('!')).IsFalse();
        var rows = await db.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();

        await Assert.That(rows.Length).IsEqualTo(ExpectedCount);
        await Assert.That(rows[0]["x"]).IsEqualTo(FirstX);
        await Assert.That(rows[0]["y"]).IsEqualTo(FirstY);
        await Assert.That(rows[0]["z"]).IsEqualTo(FirstZ);
        await Assert.That(rows[1]["x"]).IsNull();
        await Assert.That(rows[1]["y"]).IsNull();
        await Assert.That(rows[1]["z"]).IsNull();
        await Assert.That(rows[2]["x"]).IsEqualTo(SecondX);
        await Assert.That(rows[2]["y"]).IsEqualTo(SecondY);
        await Assert.That(rows[2]["z"]).IsEqualTo(SecondZ);
        await Assert.That(rows[3]["x"]).IsNull();
        await Assert.That(rows[3]["y"]).IsNull();
        await Assert.That(rows[3]["z"]).IsNull();
    }
}
