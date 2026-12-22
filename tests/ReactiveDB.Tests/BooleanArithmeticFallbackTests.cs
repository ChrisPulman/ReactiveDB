// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks that boolean storage lanes do not become numeric arithmetic kernels.</summary>
public sealed class BooleanArithmeticFallbackTests
{
    /// <summary>Fixture row count including a null boolean.</summary>
    private const int RowCount = 3;

    /// <summary>Sum of true and one under scalar arithmetic.</summary>
    private const int FirstResult = 2;

    /// <summary>Arithmetic result column.</summary>
    private const string Result = "v";

    /// <summary>Checks scalar behavior for boolean operands in projections, aggregates and grouping.</summary>
    /// <param name="sql">Query with a boolean arithmetic operand.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("SELECT b + 1 AS v FROM t")]
    [Arguments("SELECT 1 - b AS v FROM t")]
    [Arguments("SELECT b * n AS v FROM t")]
    [Arguments("SELECT d / b AS v FROM t")]
    [Arguments("SELECT b // n AS v FROM t")]
    [Arguments("SELECT n % b AS v FROM t")]
    [Arguments("SELECT b + b AS v FROM t")]
    [Arguments("SELECT (n + 2) * (b + 1) AS v FROM t")]
    [Arguments("SELECT SUM(b + 1) AS v FROM t")]
    [Arguments("SELECT COUNT(b + 1) FILTER (WHERE n > 0) AS v FROM t")]
    [Arguments("SELECT b + 1 AS v, COUNT(*) AS c FROM t GROUP BY b + 1")]
    public async Task BooleanOperand_UsesRowSemantics(string sql)
    {
        var db = await CreateAsync();
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(db, sql, SqlVectorizedFixture.None);
        await Assert.That(result.StartsWith('!')).IsFalse();
        await Assert.That(result.Length).IsGreaterThan(0);
    }

    /// <summary>Preserves scalar values and null propagation for a boolean operand.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BooleanAddition_PreservesScalarValues()
    {
        var db = await CreateAsync();
        var rows = await db.Current.QuerySql("SELECT b + 1 AS v FROM t", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[0][Result]).IsEqualTo(FirstResult);
        await Assert.That(rows[1][Result]).IsEqualTo(1);
        await Assert.That(rows[RowCount - 1][Result]).IsNull();
    }

    /// <summary>Preserves a quotient function's nonnumeric-operand error in every execution mode.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BooleanQuotientFunction_PreservesScalarError()
    {
        var db = await CreateAsync();
        const string sql = "SELECT divide(b, n) AS v FROM t";
        await Assert.That(await SqlVectorizedFixture.PlanAsync(db, $"EXPLAIN {sql}", SqlVectorizedFixture.Vectorized)).IsEqualTo(SqlVectorizedFixture.None);
        await Assert.That(async () => await SqlVectorizedFixture.RunAsync(db, sql, false, VectorExecution.Vector)).Throws<FormatException>();
        await Assert.That(async () => await SqlVectorizedFixture.RunAsync(db, sql, true, VectorExecution.Scalar)).Throws<FormatException>();
        await Assert.That(async () => await SqlVectorizedFixture.RunAsync(db, sql, true, VectorExecution.Vector)).Throws<FormatException>();
    }

    /// <summary>Creates mixed boolean and numeric inputs.</summary>
    /// <returns>The populated database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (b BOOLEAN, n INTEGER, d DOUBLE)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync("INSERT INTO t VALUES (TRUE, 2, 2.5), (FALSE, 4, 4.5), (NULL, 6, 6.5)", CancellationToken.None);
        return db;
    }
}
