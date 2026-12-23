// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks lowered integer arithmetic predicates against row execution.</summary>
public sealed class SqlArithmeticWhereTests
{
    /// <summary>Population spanning two complete batches and a tail.</summary>
    private const int RecordCount = 4099;

    /// <summary>Expected lowering for a filtered direct projection.</summary>
    private const string ProjectionPlan = "scan, filter, projection";

    /// <summary>Checks arithmetic, column comparisons, swapped constants and nested expressions.</summary>
    /// <param name="predicate">Integer arithmetic WHERE predicate.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("a + 3 > 0")]
    [Arguments("a - 3 <= -1")]
    [Arguments("a * 2 >= 4")]
    [Arguments("a // 3 = 2")]
    [Arguments("a % 3 <> 0")]
    [Arguments("0 < a + 3")]
    [Arguments("-1 >= a - 3")]
    [Arguments("4 <= a * 2")]
    [Arguments("2 = a // 3")]
    [Arguments("0 != a % 3")]
    [Arguments("a + 3 > c")]
    [Arguments("c <= a - 3")]
    [Arguments("a * 2 >= c")]
    [Arguments("a // 3 = c")]
    [Arguments("c <> a % 3")]
    [Arguments("b + 3 > c")]
    [Arguments("c < b - 3")]
    [Arguments("b * 2 >= 100")]
    [Arguments("b // 7 < 100")]
    [Arguments("b % 7 <> 0")]
    [Arguments(" ( ( a + 3 ) * ( c - 2 ) ) >= 10 ")]
    [Arguments("100 > (b - 5) + (c * 3)")]
    [Arguments("a + 3 > 0 AND c % 3 <> 0")]
    [Arguments("a // 3 < -2 OR c * 2 >= 10")]
    public async Task DifferentialPredicate(string predicate)
    {
        var database = await CreateAsync();
        var projected = await SqlVectorizedFixture.AssertEquivalentAsync(database, $"SELECT a,b,c FROM t WHERE {predicate}", ProjectionPlan);
        await Assert.That(projected.StartsWith('!')).IsFalse();
        await Assert.That(projected.Length).IsGreaterThan(0);
        var reduced = await SqlVectorizedFixture.AssertEquivalentAsync(
            database,
            $"SELECT COUNT(*) AS n,SUM(a) AS total,MIN(b) AS smallest FROM t WHERE {predicate}",
            SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(reduced.StartsWith('!')).IsFalse();
    }

    /// <summary>Creates safe signed integer inputs with independent null patterns.</summary>
    /// <returns>Populated native SQL table.</returns>
    private static async Task<Database> CreateAsync()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (a INTEGER,b BIGINT,c INTEGER)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync(
            "INSERT INTO t SELECT CASE WHEN i % 11 = 0 THEN NULL ELSE i % 101 - 50 END, "
            + "CASE WHEN i % 13 = 0 THEN NULL ELSE i * 37 - 5000 END, "
            + $"CASE WHEN i % 7 = 0 THEN NULL ELSE i % 17 - 8 END FROM range({RecordCount}) r(i)",
            CancellationToken.None);
        return database;
    }
}
