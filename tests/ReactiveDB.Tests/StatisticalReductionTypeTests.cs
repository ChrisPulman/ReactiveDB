// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks declared CTAS types for statistical reductions.</summary>
public sealed class StatisticalReductionTypeTests
{
    /// <summary>Rows in the populated input group.</summary>
    private const int InputCount = 3;

    /// <summary>Population variance of the distinct values 1 and 2.</summary>
    private const double DistinctVariance = 0.25D;

    /// <summary>Preserves statistical result declarations for empty and populated groups and windows.</summary>
    /// <param name="expression">Aggregate expression.</param>
    /// <param name="expected">Declared output type.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("var_pop(x)", "DOUBLE")]
    [Arguments("variance_pop(x)", "DOUBLE")]
    [Arguments("var_samp(x)", "DOUBLE")]
    [Arguments("var_sample(x)", "DOUBLE")]
    [Arguments("variance(x)", "DOUBLE")]
    [Arguments("stddev_pop(x)", "DOUBLE")]
    [Arguments("stddev_samp(x)", "DOUBLE")]
    [Arguments("stddev(x)", "DOUBLE")]
    [Arguments("sem(x)", "DOUBLE")]
    [Arguments("covar_pop(y,x)", "DOUBLE")]
    [Arguments("covar_samp(y,x)", "DOUBLE")]
    [Arguments("corr(y,x)", "DOUBLE")]
    [Arguments("regr_avgx(y,x)", "DOUBLE")]
    [Arguments("regr_avgy(y,x)", "DOUBLE")]
    [Arguments("regr_sxx(y,x)", "DOUBLE")]
    [Arguments("regr_syy(y,x)", "DOUBLE")]
    [Arguments("regr_sxy(y,x)", "DOUBLE")]
    [Arguments("regr_slope(y,x)", "DOUBLE")]
    [Arguments("regr_intercept(y,x)", "DOUBLE")]
    [Arguments("regr_r2(y,x)", "DOUBLE")]
    [Arguments("regr_count(y,x)", "UINTEGER")]
    public async Task StatisticalDeclarations(string expression, string expected)
    {
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE source (g INTEGER, x INTEGER, y BIGINT)", token);
        _ = await database.ExecuteSqlAsync("INSERT INTO source VALUES (1,1,2),(1,2,4),(1,3,6)", token);
        _ = await database.ExecuteSqlAsync($"CREATE TABLE empty_global AS SELECT {expression} AS v FROM source WHERE FALSE", token);
        _ = await database.ExecuteSqlAsync($"CREATE TABLE empty_grouped AS SELECT {expression} AS v FROM source WHERE FALSE GROUP BY g", token);
        _ = await database.ExecuteSqlAsync($"CREATE TABLE populated_grouped AS SELECT {expression} AS v FROM source GROUP BY g", token);
        _ = await database.ExecuteSqlAsync($"CREATE TABLE empty_window AS SELECT {expression} OVER (PARTITION BY g) AS v FROM source WHERE FALSE", token);
        _ = await database.ExecuteSqlAsync($"CREATE TABLE populated_window AS SELECT {expression} OVER (PARTITION BY g) AS v FROM source", token);

        string[] tables = ["empty_global", "empty_grouped", "populated_grouped", "empty_window", "populated_window"];
        foreach (var table in tables)
        {
            var schema = await database.Current.QuerySql($"SELECT type FROM pragma_table_info('{table}')", token).SingleAsync();
            await Assert.That(schema["type"]).IsEqualTo(expected).Because($"{expression} in {table}");
        }

        await Assert.That((await database.Current.QuerySql("SELECT v FROM empty_global", token).ToArrayAsync()).Length).IsEqualTo(1);
        await Assert.That((await database.Current.QuerySql("SELECT v FROM empty_grouped", token).ToArrayAsync()).Length).IsEqualTo(0);
        await Assert.That((await database.Current.QuerySql("SELECT v FROM populated_grouped", token).ToArrayAsync()).Length).IsEqualTo(1);
        await Assert.That((await database.Current.QuerySql("SELECT v FROM empty_window", token).ToArrayAsync()).Length).IsEqualTo(0);
        await Assert.That((await database.Current.QuerySql("SELECT v FROM populated_window", token).ToArrayAsync()).Length).IsEqualTo(InputCount);
    }

    /// <summary>Preserves declarations when filters remove rows and DISTINCT is applied.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task FilterAndDistinct()
    {
        var database = new Database();
        var token = CancellationToken.None;
        _ = await database.ExecuteSqlAsync("CREATE TABLE source (g INTEGER, x INTEGER, y BIGINT)", token);
        _ = await database.ExecuteSqlAsync("INSERT INTO source VALUES (1,1,2),(1,1,2),(1,2,4)", token);
        _ = await database.ExecuteSqlAsync(
            "CREATE TABLE reduced AS SELECT var_pop(DISTINCT x) AS v, regr_count(y,x) FILTER (WHERE x > 10) AS n FROM source GROUP BY g",
            token);
        var schema = await database.Current.QuerySql("SELECT string_agg(type, ', ' ORDER BY cid) AS types FROM pragma_table_info('reduced')", token).SingleAsync();
        await Assert.That(schema["types"]).IsEqualTo("DOUBLE, UINTEGER");
        var row = await database.Current.QuerySql("SELECT v,n FROM reduced", token).SingleAsync();
        await Assert.That(row["v"]).IsEqualTo(DistinctVariance);
        await Assert.That(Convert.ToUInt32(row["n"], System.Globalization.CultureInfo.InvariantCulture)).IsEqualTo(0U);
    }
}
