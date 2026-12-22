// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks floating quotient and remainder across SQL execution paths.</summary>
public sealed class BatchQuotientFloatingTests
{
    /// <summary>Expected lowered plan.</summary>
    private const string ProjectionPlan = "scan, computed projection";

    /// <summary>Number of input rows.</summary>
    private const int RecordCount = 7;

    /// <summary>Floating and mixed integer operands preserve zero, sign and null behavior.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task QuotientAndRemainderMatchRowEngine()
    {
        var db = await CreateAsync();
        string[] queries =
        [
            "SELECT d // e AS quotient, d % e AS remainder FROM t",
            "SELECT d // i AS quotient, d % i AS remainder FROM t",
            "SELECT i // e AS quotient, i % e AS remainder FROM t",
        ];

        foreach (var sql in queries)
        {
            var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, ProjectionPlan);
            await Assert.That(result.StartsWith('!')).IsFalse();
            await Assert.That(result.AsSpan().Count('\n')).IsEqualTo(RecordCount);
            await Assert.That(result.Contains("quotient=:;", StringComparison.Ordinal)).IsTrue();
            await Assert.That(result.Contains("remainder=:;", StringComparison.Ordinal)).IsTrue();
        }

        var floating = await SqlVectorizedFixture.AssertEquivalentAsync(db, queries[0], ProjectionPlan);
        await Assert.That(floating.Contains("remainder=Double:-1.5;", StringComparison.Ordinal)).IsTrue();
        await Assert.That(floating.Contains("remainder=Double:NaN;", StringComparison.Ordinal)).IsTrue();
    }

    /// <summary>Creates double and integer inputs with independently null operands and zero divisors.</summary>
    /// <returns>The populated database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (d DOUBLE, e DOUBLE, i INTEGER)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t VALUES (7.5, 2.0, 3), (-7.5, 2.0, -3), (7.5, -2.0, 0), "
            + "(1.0, 0.0, 1), (0.0, 0.0, 0), (NULL, 2.0, 2), (2.0, NULL, NULL)",
            CancellationToken.None);
        return db;
    }
}
