// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks statement arithmetic settings on nullable batch lanes.</summary>
public sealed class BatchArithmeticSettingTests
{
    /// <summary>Strict exact and floating zero division fails only when the row is observed.</summary>
    /// <param name="setting">Arithmetic setting.</param>
    /// <param name="expression">Computed projection.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments("arithmetic_profile = 'v1'", "i // k")]
    [Arguments("arithmetic_profile = 'v1'", "i % k")]
    [Arguments("arithmetic_profile = 'v1'", "d // e")]
    [Arguments("arithmetic_profile = 'v1'", "i // e")]
    [Arguments("arithmetic_profile = 'v1'", "d // k")]
    [Arguments("arithmetic_profile = 'v1'", "(i // k) + i")]
    [Arguments("arithmetic_profile = 'v1'", "(i // k) * (i % k)")]
    [Arguments("arithmetic_profile = 'v1'", "(i * 1.25) % k")]
    [Arguments("arithmetic_profile = 'v1'", "(i * 1.25) // k")]
    [Arguments("arithmetic_profile = 'v1'", "i // (k * 1.25)")]
    [Arguments("arithmetic_profile = 'v1'", "(i * 1.25) // (k * 1.25)")]
    [Arguments("ieee_floating_point_ops = false", "d // e")]
    [Arguments("ieee_floating_point_ops = false", "d / e")]
    [Arguments("ieee_floating_point_ops = false", "d % e")]
    [Arguments("ieee_floating_point_ops = false", "i / k")]
    [Arguments("ieee_floating_point_ops = false", "d / k")]
    [Arguments("ieee_floating_point_ops = false", "i % e")]
    public async Task ZeroDivisorsAreDeferredUntilObserved(string setting, string expression)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (id INTEGER, i INTEGER, k INTEGER, d DOUBLE, e DOUBLE)", default);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (1, 7, 2, 7.5, 2.0), (2, 1, 0, 1.0, 0.0), (3, NULL, 0, NULL, 0.0), (4, 1, NULL, 1.0, NULL)", default);
        _ = await db.ExecuteSqlAsync($"SET {setting}", default);
        SqlVectorization.Enabled = false;
        try
        {
            await Assert.That(async () => await db.Current.QuerySql($"SELECT {expression} AS value FROM t", default).ToArrayAsync()).Throws<DivideByZeroException>();
        }
        finally
        {
            SqlVectorization.Enabled = true;
        }

        foreach (var mode in new[] { VectorExecution.Scalar, VectorExecution.Vector })
        {
            SqlVectorization.Mode = mode;
            try
            {
                var safe = await db.Current.QuerySql($"SELECT {expression} AS value FROM t WHERE id = 1", default).ToArrayAsync();
                await Assert.That(safe.Length).IsEqualTo(1);
                var nulls = await db.Current.QuerySql($"SELECT {expression} AS value FROM t WHERE id > 2", default).ToArrayAsync();
                await Assert.That(Array.TrueForAll(nulls, static row => row["value"] is null)).IsTrue();
                await Assert.That(async () => await db.Current.QuerySql($"SELECT {expression} AS value FROM t", default).ToArrayAsync()).Throws<DivideByZeroException>();
                var again = await db.Current.QuerySql($"SELECT {expression} AS value FROM t WHERE id = 1", default).ToArrayAsync();
                await Assert.That(again.Length).IsEqualTo(1);
            }
            finally
            {
                SqlVectorization.Mode = VectorExecution.Vector;
            }
        }
    }

    /// <summary>Integer division changes the bound operator and preserves the zero profile.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task IntegerDivisionSettingRewritesBatchProjection()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (i INTEGER, k INTEGER)", default);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (7, 2), (1, 0)", default);
        _ = await db.ExecuteSqlAsync("SET integer_division = true", default);
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, "SELECT i / k AS value FROM t", "scan, computed projection");
        await Assert.That(result).IsEqualTo("value=Int32:3;\nvalue=:;\n");
        _ = await db.ExecuteSqlAsync("SET arithmetic_profile = 'v1'", default);
        await Assert.That(async () => await db.Current.QuerySql("SELECT i / k AS value FROM t", default).ToArrayAsync()).Throws<DivideByZeroException>();
    }
}
