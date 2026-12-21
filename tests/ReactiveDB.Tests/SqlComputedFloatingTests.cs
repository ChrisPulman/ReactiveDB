// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks IEEE DOUBLE results across row and computed scan execution.</summary>
public sealed class SqlComputedFloatingTests
{
    /// <summary>Fixture quotient.</summary>
    private const string Quotient = "quotient";

    /// <summary>Fixture result count.</summary>
    private const int ResultCount = 10;

    /// <summary>Computed arithmetic over zeros and nonfinite inputs retains scalar semantics.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FloatingResultsMatchRows()
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE t (d DOUBLE)", CancellationToken.None);
        _ = await db.ExecuteSqlAsync(
            "INSERT INTO t VALUES (0e0), (CAST('-0' AS DOUBLE)), (1e0), (-1e0), "
            + "(CAST('NaN' AS DOUBLE)), (CAST('Infinity' AS DOUBLE)), (CAST('-Infinity' AS DOUBLE)), "
            + "(1e-300), (-1e-300), (NULL)", CancellationToken.None);
        const string sql = "SELECT d / 0e0 AS quotient, d * -1e0 AS negated, d + 1e0 AS increased, d - 1e0 AS decreased FROM t";
        var expected = await RunAsync(db, sql, false, VectorExecution.Vector);
        await Assert.That(expected.Length).IsEqualTo(ResultCount);
        await Assert.That(double.IsNaN((double)expected[0][Quotient]!)).IsTrue();
        await Assert.That(BitConverter.DoubleToInt64Bits((double)expected[0]["negated"]!)).IsEqualTo(long.MinValue);
        await Assert.That((double)expected[2][Quotient]!).IsEqualTo(double.PositiveInfinity);
        await Assert.That((double)expected[3][Quotient]!).IsEqualTo(double.NegativeInfinity);
        await Assert.That(await SqlVectorizedFixture.PlanAsync(db, $"EXPLAIN {sql}", SqlVectorizedFixture.Vectorized)).IsEqualTo("scan, computed projection");
        foreach (var mode in new[] { VectorExecution.Scalar, VectorExecution.Vector })
        {
            var actual = await RunAsync(db, sql, true, mode);
            await Assert.That(actual.Length).IsEqualTo(expected.Length);
            for (var index = 0; index < expected.Length; index++)
            {
                foreach (var name in new[] { Quotient, "negated", "increased", "decreased" })
                {
                    var reference = expected[index][name];
                    var value = actual[index][name];
                    if (reference is null)
                    {
                        await Assert.That(value).IsNull();
                    }
                    else if (double.IsNaN((double)reference))
                    {
                        await Assert.That(value is double number && double.IsNaN(number)).IsTrue();
                    }
                    else
                    {
                        await Assert.That(value is double).IsTrue();
                        await Assert.That(BitConverter.DoubleToInt64Bits((double)value!)).IsEqualTo(BitConverter.DoubleToInt64Bits((double)reference));
                    }
                }
            }
        }
    }

    /// <summary>Executes a public SQL query with the requested lowering mode.</summary>
    /// <param name="db">Input database.</param>
    /// <param name="sql">Query text.</param>
    /// <param name="lowered">Whether to enable vectorized scans.</param>
    /// <param name="mode">Computed kernel mode.</param>
    /// <returns>Materialized rows.</returns>
    private static async Task<IReadOnlyDictionary<string, object?>[]> RunAsync(Database db, string sql, bool lowered, VectorExecution mode)
    {
        SqlVectorization.Enabled = lowered;
        SqlVectorization.Mode = mode;
        try
        {
            return await db.Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        }
        finally
        {
            SqlVectorization.Enabled = true;
            SqlVectorization.Mode = VectorExecution.Vector;
        }
    }
}
