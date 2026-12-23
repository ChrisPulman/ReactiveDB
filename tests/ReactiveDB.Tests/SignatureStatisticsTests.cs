// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks statistical signature metadata against representative aggregate execution.</summary>
public sealed class SignatureStatisticsTests
{
    /// <summary>Checks fixed statistical and count result declarations.</summary>
    /// <param name="function">Registered aggregate name.</param>
    /// <param name="type">Declared SQL return type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("corr", "DOUBLE")]
    [Arguments("var_pop", "DOUBLE")]
    [Arguments("stddev_samp", "DOUBLE")]
    [Arguments("regr_count", "UINTEGER")]
    [Arguments("median", "ANY")]
    public async Task MetadataMatchesImplementedResults(string function, string type)
    {
        var row = await new Database().Current.QuerySql(
            $"SELECT function_type,return_type FROM reactivedb_functions() WHERE function_name='{function}'",
            CancellationToken.None).SingleAsync();
        await Assert.That(row["function_type"]).IsEqualTo("aggregate");
        await Assert.That(row["return_type"]).IsEqualTo(type);
    }

    /// <summary>Executes paired moments, sample dispersion and exact quantile aliases.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RepresentativeStatisticsExecute()
    {
        const double variance = 1;
        const double median = 2;
        const uint pairs = 3;
        const string sql = "SELECT corr(x,x) AS correlation,var_samp(x) AS variance,median(x) AS middle,"
            + "quantile_disc(x,0.5) AS discrete,regr_count(x,x) AS pairs FROM (VALUES (1),(2),(3),(NULL)) t(x)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        const double tolerance = 1e-14;
        await Assert.That(Math.Abs((double)row["correlation"]! - 1D)).IsLessThan(tolerance);
        await Assert.That(row["variance"]).IsEqualTo(variance);
        await Assert.That(row["middle"]).IsEqualTo(median);
        const int discreteValue = 2;
        await Assert.That(row["discrete"]).IsEqualTo(discreteValue);
        await Assert.That(row["pairs"]).IsEqualTo(pairs);
    }
}
