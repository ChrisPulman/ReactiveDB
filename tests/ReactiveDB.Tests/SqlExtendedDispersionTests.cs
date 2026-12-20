// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks dispersion of wide integer observations.</summary>
public sealed class SqlExtendedDispersionTests
{
    /// <summary>Sample variance for values separated by two.</summary>
    private const double SampleVariance = 2.0;

    /// <summary>Number of zeroes in the large decimal origin.</summary>
    private const int OriginZeroes = 100;

    /// <summary>Checks wide carriers, nulls, and mixed integral inputs in both orders.</summary>
    /// <param name="values">SQL values forming the input.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments("(1::BIGNUM), (3::BIGNUM), (NULL)")]
    [Arguments("(1::UHUGEINT), (3::UHUGEINT), (NULL)")]
    [Arguments("(1::BIGNUM), (3)")]
    [Arguments("(1), (3::BIGNUM)")]
    [Arguments("(1::UHUGEINT), (3::BIGNUM)")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SmallWideAndMixedValues(string values) => CheckStatistics(values);

    /// <summary>Retains differences smaller than the precision of a double at the wide origin.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LargeNearbyValues()
    {
        var origin = $"1{new string('0', OriginZeroes)}";
        await CheckStatistics($"('{origin}'::BIGNUM), ('{origin}'::BIGNUM + 2), (NULL)");
        await CheckStatistics($"('-{origin}'::BIGNUM), ('-{origin}'::BIGNUM - 2)");
        await CheckStatistics("('340282366920938463463374607431768211453'::UHUGEINT), "
            + "('340282366920938463463374607431768211455'::UHUGEINT)");
        await CheckStatistics("('340282366920938463463374607431768211453'::UHUGEINT), "
            + "('340282366920938463463374607431768211455'::BIGNUM)");
    }

    /// <summary>Checks singleton and all-null wide inputs.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task EmptyAndSingleton()
    {
        const string sql = "SELECT var_pop(v) AS pop, var_samp(v) AS sample, stddev_pop(v) AS deviation, sem(v) AS error "
            + "FROM (VALUES (NULL), ('100000000000000000000'::BIGNUM)) t(v)";
        var snapshot = new Database().Current;
        var single = await snapshot.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(single["pop"]).IsEqualTo(0.0);
        await Assert.That(single["sample"]).IsNull();
        await Assert.That(single["deviation"]).IsEqualTo(0.0);
        await Assert.That(single["error"]).IsNull();
        var empty = await snapshot.QuerySql("SELECT var_pop(v) AS pop FROM (VALUES (NULL), (NULL)) t(v)", CancellationToken.None).SingleAsync();
        await Assert.That(empty["pop"]).IsNull();
    }

    /// <summary>Computes sample variance and deviations in a window over three wide observations.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task WideWindow()
    {
        var origin = $"1{new string('0', OriginZeroes)}";
        const double variance = 4.0;
        const double deviation = 2.0;
        var sql = $"SELECT variance(v) OVER () AS variance_value, stddev(v) OVER () AS deviation FROM (VALUES ('{origin}'::BIGNUM), ('{origin}'::BIGNUM + 2), ('{origin}'::BIGNUM + 4)) t(v)";
        var rows = await new Database().Current.QuerySql(sql, CancellationToken.None).ToArrayAsync();
        foreach (var row in rows)
        {
            await Assert.That(row["variance_value"]).IsEqualTo(variance);
            await Assert.That(row["deviation"]).IsEqualTo(deviation);
        }
    }

    /// <summary>Checks one-unit changes across the signed and unsigned 64-bit boundaries.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MixedCounterBoundaries()
    {
        const int count = 2;
        const double expected = 0.5;
        object[] origins = [long.MinValue, long.MaxValue, ulong.MaxValue, 1L, 1UL];
        foreach (var origin in origins)
        {
            var stats = new SqlDispersion();
            stats.Add(origin, 1);
            stats.Add(SqlBigNumber.Integer(origin) + 1, count);
            await Assert.That(stats.Result("VAR_SAMP", count)).IsEqualTo(expected);
        }
    }

    /// <summary>Exercises a shift from ordinary input to wide integers and mixed numeric offsets.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MixedCarriersRetainOrigin()
    {
        const int second = 2;
        const int third = 3;
        const double expected = 1.0;
        object[] finalValues = [(decimal)third, (double)third, (float)third, ExactDecimal.Parse("3.0")];
        foreach (var value in finalValues)
        {
            var stats = new SqlDispersion();
            stats.Add(1, 1);
            stats.Add((Int128)second, second);
            stats.Add(value, third);
            await Assert.That(stats.Result("VAR_SAMP", third)).IsEqualTo(expected);
        }
    }

    /// <summary>Asserts all second-moment statistics for two observations separated by two.</summary>
    /// <param name="values">SQL values forming the input.</param>
    /// <returns>Test completion.</returns>
    private static async Task CheckStatistics(string values)
    {
        var sql = $"SELECT var_pop(v) AS pop, var_samp(v) AS sample, stddev_pop(v) AS pop_deviation, stddev_samp(v) AS sample_deviation, sem(v) AS error FROM (VALUES {values}) t(v)";
        var row = await new Database().Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["pop"]).IsEqualTo(1.0);
        await Assert.That(row["sample"]).IsEqualTo(SampleVariance);
        await Assert.That(row["pop_deviation"]).IsEqualTo(1.0);
        await Assert.That(row["sample_deviation"]).IsEqualTo(Math.Sqrt(SampleVariance));
        await Assert.That(row["error"]).IsEqualTo(1.0);
    }
}
