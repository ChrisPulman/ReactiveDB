// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks vectorized statistical reductions on narrow integer columns.</summary>
public sealed class SqlIntegerStatisticsNarrowTests
{
    /// <summary>Unary reductions cover each signed and unsigned narrow integer type.</summary>
    /// <param name="column">Column to reduce.</param>
    /// <param name="population">Expected population variance.</param>
    /// <param name="sample">Expected sample variance.</param>
    /// <param name="deviation">Expected population standard deviation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("a", "1", "2", "1")]
    [Arguments("b", "1", "2", "1")]
    [Arguments("u", "4", "8", "2")]
    [Arguments("v", "1", "2", "1")]
    public async Task UnaryNarrowStatistics(string column, string population, string sample, string deviation)
    {
        var database = await CreateAsync();
        var sql = $"SELECT VAR_POP({column}) AS pop, VAR_SAMP({column}) AS sample, STDDEV_POP({column}) AS dev FROM t";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, SqlVectorizedFixture.Aggregate);
        await Assert.That(result.Contains($"pop=Double:{population};sample=Double:{sample};dev=Double:{deviation};", StringComparison.Ordinal)).IsTrue();
    }

    /// <summary>Paired reductions preserve mixed signed and unsigned values and skip null pairs.</summary>
    /// <param name="response">Response column.</param>
    /// <param name="predictor">Predictor column.</param>
    /// <param name="covariance">Expected population covariance.</param>
    /// <param name="slope">Expected regression slope.</param>
    /// <param name="intercept">Expected regression intercept.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("u", "b", "2", "2", "3")]
    [Arguments("a", "v", "1", "1", "-2")]
    [Arguments("v", "a", "1", "1", "2")]
    [Arguments("b", "u", "2", "0.5", "-1.5")]
    public async Task MixedNarrowPairedStatistics(string response, string predictor, string covariance, string slope, string intercept)
    {
        var database = await CreateAsync();
        var sql = $"SELECT REGR_COUNT({response},{predictor}) AS n, COVAR_POP({response},{predictor}) AS pop, "
            + $"REGR_SLOPE({response},{predictor}) AS slope, REGR_INTERCEPT({response},{predictor}) AS intercept FROM t";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, SqlVectorizedFixture.Aggregate);
        var expected = $"n=UInt32:2;pop=Double:{covariance};slope=Double:{slope};intercept=Double:{intercept};";
        await Assert.That(result.Contains(expected, StringComparison.Ordinal)).IsTrue();
    }

    /// <summary>Groups narrow reductions including a group containing only null pairs.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task GroupedNullPairs()
    {
        var database = await CreateAsync();
        const string sql = "SELECT g, VAR_POP(a) AS pop, REGR_COUNT(u,b) AS n, REGR_SLOPE(u,b) AS slope FROM t GROUP BY g";
        var result = await SqlVectorizedFixture.AssertEquivalentAsync(database, sql, SqlVectorizedFixture.Grouped);
        await Assert.That(result.Contains("g=Int32:1;pop=Double:1;n=UInt32:2;slope=Double:2;", StringComparison.Ordinal)).IsTrue();
        await Assert.That(result.Contains("g=Int32:2;pop=:;n=UInt32:0;slope=:;", StringComparison.Ordinal)).IsTrue();
    }

    /// <summary>Creates two comparable observations and an all-null group.</summary>
    /// <returns>Populated database.</returns>
    private static async Task<Database> CreateAsync()
    {
        var database = new Database();
        _ = await database.ExecuteSqlAsync("CREATE TABLE t (g INTEGER, a TINYINT, b SMALLINT, u UTINYINT, v USMALLINT)", CancellationToken.None);
        _ = await database.ExecuteSqlAsync("INSERT INTO t VALUES (1,-1,-1,1,1), (1,1,1,5,3), (2,NULL,NULL,NULL,NULL)", CancellationToken.None);
        return database;
    }
}
