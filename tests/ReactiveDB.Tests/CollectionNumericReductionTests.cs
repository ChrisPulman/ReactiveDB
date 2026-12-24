// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using static ReactiveDB.Tests.SqlCatalogTestHelpers;

namespace ReactiveDB.Tests;

/// <summary>Verifies typed numeric list reductions independently of observed rows.</summary>
public sealed class CollectionNumericReductionTests
{
    /// <summary>Both shortcut and named reductions over a fixed array.</summary>
    private const string Projection = "SELECT list_sum(items) AS total, array_aggr(items, 'mean') AS mean_value FROM samples";

    /// <summary>Expected mean of the two non-null integers.</summary>
    private const double Mean = 3.5;

    /// <summary>Expected total of the two non-null integers.</summary>
    private static readonly Int128 Total = 7;

    /// <summary>Declaration binding does not depend on a non-null element or a populated table.</summary>
    /// <param name="input">Element declaration.</param>
    /// <param name="sum">Expected sum declaration.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("BOOLEAN", "HUGEINT")]
    [Arguments("SMALLINT", "HUGEINT")]
    [Arguments("UBIGINT", "HUGEINT")]
    [Arguments("HUGEINT", "HUGEINT")]
    [Arguments("UHUGEINT", "BIGNUM")]
    [Arguments("BIGNUM", "BIGNUM")]
    [Arguments("FLOAT", "DOUBLE")]
    [Arguments("DOUBLE", "DOUBLE")]
    [Arguments("DECIMAL(18,4)", "DECIMAL(38,4)")]
    public async Task EmptyAndNullAsync(string input, string sum)
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync($"CREATE TABLE samples(items {input}[])", token);
        _ = await db.ExecuteSqlAsync($"CREATE TABLE no_rows AS {Projection}", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO samples VALUES (NULL), ([]), ([NULL,NULL])", token);
        _ = await db.ExecuteSqlAsync($"CREATE TABLE no_values AS {Projection}", token);
        foreach (var name in new[] { "no_rows", "no_values" })
        {
            await Assert.That(await ReadAsync(db.Current, $"SELECT type FROM pragma_table_info('{name}') ORDER BY cid")).IsEqualTo($"{sum},DOUBLE");
        }

        await Assert.That(await ReadAsync(db.Current, "SELECT total FROM no_values")).IsEqualTo("NULL,NULL,NULL");
        await Assert.That(await ReadAsync(db.Current, "SELECT mean_value FROM no_values")).IsEqualTo("NULL,NULL,NULL");
    }

    /// <summary>Typed statistical reductions agree across list, grouped and window projections.</summary>
    /// <param name="projection">Equivalent operations over different input shapes.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("list_fsum(items), list_favg(items), list_product(items), list_geomean(items), list_skewness(items), list_kurtosis_pop(items), list_entropy(items), list_approx_count_distinct(items)")]
    [Arguments("fsum(x), favg(x), product(x), geomean(x), skewness(x), kurtosis_pop(x), entropy(x), approx_count_distinct(x)")]
    [Arguments("fsum(x) OVER (), favg(x) OVER (), product(x) OVER (), geomean(x) OVER (), skewness(x) OVER (), kurtosis_pop(x) OVER (), entropy(x) OVER (), approx_count_distinct(x) OVER ()")]
    public async Task StatisticsAsync(string projection)
    {
        var db = new Database();
        _ = await db.ExecuteSqlAsync("CREATE TABLE readings (x INTEGER, items INTEGER[])", default);
        var fields = projection.Split(", ");
        for (var index = 0; index < fields.Length; index++)
        {
            fields[index] = $"{fields[index]} AS result_{index}";
        }

        _ = await db.ExecuteSqlAsync($"CREATE TABLE summary AS SELECT {string.Join(", ", fields)} FROM readings", default);
        const string sql = "SELECT type FROM pragma_table_info('summary') ORDER BY cid";
        await Assert.That(await ReadAsync(db.Current, sql)).IsEqualTo("DOUBLE,DOUBLE,DOUBLE,DOUBLE,DOUBLE,DOUBLE,DOUBLE,BIGINT");
    }

    /// <summary>Checks runtime carriers for ordinary, extended and exact inputs.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ValuesAsync()
    {
        var db = new Database();
        var token = CancellationToken.None;
        _ = await db.ExecuteSqlAsync("CREATE TABLE samples(items INTEGER[3], amounts DECIMAL(12,2)[], wide UHUGEINT[], flags BOOLEAN[])", token);
        _ = await db.ExecuteSqlAsync("INSERT INTO samples VALUES ([3,NULL,4],[1.25,2.50],[1,2],[TRUE,FALSE,TRUE])", token);
        var row = await db.Current.QuerySql(Projection, token).SingleAsync();
        await Assert.That(row["total"]).IsEqualTo((decimal)Total);
        await Assert.That(row["mean_value"]).IsEqualTo((decimal)Mean);
        const string sql = "SELECT list_aggregate(amounts,'sum') AS exact_total, list_avg(amounts) AS average, "
            + "list_sum(wide) AS extended, list_sum(flags) AS positives FROM samples";
        var sums = await db.Current.QuerySql(sql, token).SingleAsync();
        const decimal exact = 3.75M;
        const decimal average = 1.875M;
        const int three = 3;
        const int two = 2;
        await Assert.That(sums["exact_total"]).IsEqualTo(exact);
        await Assert.That(sums["average"]).IsEqualTo(average);
        await Assert.That(sums["extended"]).IsEqualTo(new BigInteger(three));
        await Assert.That(sums["positives"]).IsEqualTo((decimal)two);
    }

    /// <summary>Stored array totals retain their carriers after replay and checkpoint recovery.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RecoverAsync()
    {
        var token = CancellationToken.None;
        await WithPathAsync(async path =>
        {
            await using (var db = await DatabaseFile.OpenAsync(path, new(), token))
            {
                _ = await db.ExecuteSqlAsync("CREATE TABLE samples(items BIGINT[3])", token);
                _ = await db.ExecuteSqlAsync($"CREATE TABLE empty_results AS {Projection}", token);
                _ = await db.ExecuteSqlAsync("INSERT INTO samples VALUES ([3,NULL,4])", token);
                _ = await db.ExecuteSqlAsync($"CREATE TABLE results AS {Projection}", token);
            }

            await using (var replayed = await DatabaseFile.OpenAsync(path, new(), token))
            {
                await VerifyAsync(replayed.Current);
                await replayed.CheckpointAsync(token);
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, new(), token);
            await VerifyAsync(reopened.Current);
        });
    }

    /// <summary>Checks the empty schema and populated projected values.</summary>
    /// <param name="snapshot">Reopened snapshot.</param>
    /// <returns>Test completion.</returns>
    private static async Task VerifyAsync(DatabaseSnapshot snapshot)
    {
        await Assert.That(await ReadAsync(snapshot, "SELECT type FROM pragma_table_info('empty_results') ORDER BY cid")).IsEqualTo("HUGEINT,DOUBLE");
        var row = await snapshot.QuerySql("SELECT * FROM results", CancellationToken.None).SingleAsync();
        await Assert.That(row["total"]).IsEqualTo(Total);
        await Assert.That(row["mean_value"]).IsEqualTo(Mean);
    }
}
