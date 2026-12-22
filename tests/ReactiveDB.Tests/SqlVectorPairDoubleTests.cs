// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks column-pair comparisons involving DOUBLE values across SQL execution modes.</summary>
public sealed class SqlVectorPairDoubleTests
{
    /// <summary>Schema for floating-point and mixed numeric column comparisons.</summary>
    private const string Schema = "CREATE TABLE t (id INTEGER, lhs DOUBLE, rhs DOUBLE, n INTEGER)";

    /// <summary>Rows cover nonfinite values, adjacent finite doubles and nulls on either side.</summary>
    private const string Values =
        "INSERT INTO t VALUES (0,0.0,-0.0,0), (1,1.0,1.0000000000000002,1), "
        + "(2,1.0000000000000002,1.0,2), (3,-1.25,2.5,-1), (4,2.5,-1.25,3), "
        + "(5,CAST('NaN' AS DOUBLE),CAST('NaN' AS DOUBLE),0), "
        + "(6,CAST('Infinity' AS DOUBLE),CAST('-Infinity' AS DOUBLE),1), "
        + "(7,CAST('-Infinity' AS DOUBLE),CAST('Infinity' AS DOUBLE),-1), "
        + "(8,NULL,1.0,1), (9,1.0,NULL,NULL), (10,NULL,NULL,NULL), "
        + "(11,CAST('NaN' AS DOUBLE),1.0,1), (12,1.0,CAST('NaN' AS DOUBLE),1)";

    /// <summary>Compares each relational operator for DOUBLE pairs and both mixed numeric orientations.</summary>
    /// <param name="predicate">Column-pair predicate.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("lhs = rhs")]
    [Arguments("lhs != rhs")]
    [Arguments("lhs < rhs")]
    [Arguments("lhs <= rhs")]
    [Arguments("lhs > rhs")]
    [Arguments("lhs >= rhs")]
    [Arguments("lhs = n")]
    [Arguments("lhs != n")]
    [Arguments("lhs < n")]
    [Arguments("lhs <= n")]
    [Arguments("lhs > n")]
    [Arguments("lhs >= n")]
    [Arguments("n = lhs")]
    [Arguments("n != lhs")]
    [Arguments("n < lhs")]
    [Arguments("n <= lhs")]
    [Arguments("n > lhs")]
    [Arguments("n >= lhs")]
    public async Task PairComparisonsMatchRowEngine(string predicate)
    {
        var database = await CreateAsync();
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(
            database,
            $"SELECT COUNT(*) AS c FROM t WHERE {predicate}",
            SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(result.StartsWith('!')).IsFalse();
    }

    /// <summary>Null operands cannot match a comparison, including inequality.</summary>
    /// <param name="predicate">Column-pair comparison.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("lhs = rhs")]
    [Arguments("lhs != rhs")]
    [Arguments("lhs < rhs")]
    [Arguments("lhs >= rhs")]
    [Arguments("lhs = n")]
    [Arguments("n != lhs")]
    public async Task NullOperandsDoNotMatch(string predicate)
    {
        var database = await CreateAsync();
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(
            database,
            $"SELECT COUNT(*) AS c FROM t WHERE ({predicate}) AND id >= 8 AND id <= 10",
            SqlVectorizedFixture.FilteredAggregate);
        await Assert.That(result).IsEqualTo("c=Int64:0;\n");
    }

    /// <summary>Creates the comparison fixture.</summary>
    /// <returns>Database containing the comparison rows.</returns>
    private static async Task<Database> CreateAsync()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync(Schema, CancellationToken.None);
        _ = await database.ExecuteSqlAsync(Values, CancellationToken.None);
        return database;
    }
}
