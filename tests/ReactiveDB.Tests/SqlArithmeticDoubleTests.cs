// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks DOUBLE arithmetic in lowered WHERE predicates against row execution.</summary>
public sealed class SqlArithmeticDoubleTests
{
    /// <summary>All arithmetic operators preserve null and floating-point behavior across batches.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ArithmeticPredicatesMatchRowExecution()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, d DOUBLE, e DOUBLE, i INTEGER, b BIGINT, s SMALLINT)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t SELECT i, CASE WHEN i % 11 = 0 THEN NULL ELSE (i % 31 - 15) / 4e0 END, "
            + "CASE WHEN i % 13 = 0 THEN NULL ELSE (i % 9 - 4) / 2e0 END, i % 7 - 3, i % 17 - 8, i % 5 - 2 FROM range(4201) r(i)",
            CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t VALUES (5000, 0e0, 0e0, 0, 0, 0), (5001, CAST('-0' AS DOUBLE), 1e0, 1, 1, 1), "
            + "(5002, CAST('NaN' AS DOUBLE), 1e0, 1, 1, 1), (5003, CAST('Infinity' AS DOUBLE), -1e0, 1, 1, 1), "
            + "(5004, CAST('-Infinity' AS DOUBLE), 1e0, -1, -1, -1), (5005, 1e-300, 2e0, 0, 0, 0), "
            + "(5006, -1e-300, -2e0, 0, 0, 0), (5007, NULL, 1e0, 1, 1, 1), (5008, 1e0, NULL, NULL, NULL, NULL)",
            CancellationToken.None);

        string[] predicates =
        [
            "d + 1e0 > 0e0",
            "d - e <= 0e0",
            "d * e >= 0e0",
            "d / e <> 1e0",
            "d // e = 0e0",
            "d % e < 1e0",
            "d / 0e0 = CAST('NaN' AS DOUBLE)",
            "d / 0e0 > 0e0",
            "d * -1e0 = 0e0",
            "d + i > 0e0",
            "b - d < 1e0",
            "d * s >= -1e0",
            "d / i <= 1e0",
            "d // b <> 2e0",
            "d % s = 0e0",
            "(d + 1e0) * 2e0 >= -3e0",
            "(d + e > 0e0 OR d * e < 0e0) AND i >= 0",
        ];
        foreach (var predicate in predicates)
        {
            var result = await SqlVectorizedFixture.AssertEquivalentAsync(
                db,
                $"SELECT COUNT(*) AS c FROM t WHERE {predicate}",
                SqlVectorizedFixture.FilteredAggregate);
            await Assert.That(result.StartsWith('!')).IsFalse();
        }
    }

    /// <summary>Projection filters retain signed zero matches while excluding nulls and tiny nonzero values.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ZeroAndNullProjection()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, d DOUBLE)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t VALUES (0, 0e0), (1, CAST('-0' AS DOUBLE)), (2, 1e-300), (3, -1e-300), (4, NULL)",
            CancellationToken.None);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(
            db,
            "SELECT id FROM t WHERE d + 0e0 = 0e0",
            "scan, filter, projection");
        await Assert.That(result).IsEqualTo("id=Int32:0;\nid=Int32:1;\n");
    }
}
