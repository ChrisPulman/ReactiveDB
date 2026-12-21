// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks computed scan projections used as set operands.</summary>
public sealed class SqlComputedSetTests
{
    /// <summary>Fixture second start.</summary>
    private const int SecondStart = 2;

    /// <summary>Fixture expected count.</summary>
    private const int ExpectedCount = 4;

    /// <summary>Fixture first x.</summary>
    private const double FirstX = 2D;

    /// <summary>Fixture first y.</summary>
    private const double FirstY = 2.5D;

    /// <summary>Fixture first z.</summary>
    private const long FirstZ = 9L;

    /// <summary>Fixture second x.</summary>
    private const double SecondX = 1.5D;

    /// <summary>Fixture second y.</summary>
    private const double SecondY = 3.5D;

    /// <summary>Fixture second z.</summary>
    private const long SecondZ = 2L;

    /// <summary>Rows spanning two full batches and a tail.</summary>
    private const int RecordCount = 4099;

    /// <summary>Compares single and mixed projections on each execution path across batch boundaries.</summary>
    /// <param name="sql">Set query with a computed operand.</param>
    /// <param name="operators">Lowering reported for the first operand.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("SELECT d + 1 AS x FROM t UNION ALL SELECT a FROM t", "scan, computed projection")]
    [Arguments("SELECT a AS x FROM t UNION ALL SELECT d + 1 FROM t", "scan, projection")]
    [Arguments("SELECT a AS x, d + 1 AS y, b AS z FROM t UNION ALL SELECT d, d + 2, a FROM t", "scan, computed projection")]
    [Arguments("SELECT d AS x, d + 2 AS y, a AS z FROM t UNION ALL SELECT a, d + 1, b FROM t", "scan, computed projection")]
    public async Task UnionAllMatchesRowEngine(string sql, string operators)
    {
        var db = await SqlVectorizedFixture.CreateAsync(RecordCount);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, operators);
        await Assert.That(result.StartsWith('!')).IsFalse();
    }

    /// <summary>Promotes direct columns by position while preserving computed values and nulls.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task UnionAllPromotesMixedProjection()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (a INTEGER, b BIGINT, d DOUBLE)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (2, 9, 1.5), (NULL, NULL, NULL)", CancellationToken.None);
        const string sql = "SELECT a AS x, d + 1 AS y, b AS z FROM t UNION ALL SELECT d, d + 2, a FROM t";
        _ = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, "scan, computed projection");
        var rows = await db.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();

        await Assert.That(rows.Length).IsEqualTo(ExpectedCount);
        await Assert.That(rows[0]["x"]).IsEqualTo(FirstX);
        await Assert.That(rows[0]["y"]).IsEqualTo(FirstY);
        await Assert.That(rows[0]["z"]).IsEqualTo(FirstZ);
        await Assert.That(rows[1]["x"]).IsNull();
        await Assert.That(rows[1]["y"]).IsNull();
        await Assert.That(rows[1]["z"]).IsNull();
        await Assert.That(rows[SecondStart]["x"]).IsEqualTo(SecondX);
        await Assert.That(rows[SecondStart]["y"]).IsEqualTo(SecondY);
        await Assert.That(rows[SecondStart]["z"]).IsEqualTo(SecondZ);
        await Assert.That(rows[3]["x"]).IsNull();
        await Assert.That(rows[3]["y"]).IsNull();
        await Assert.That(rows[3]["z"]).IsNull();
    }
}
