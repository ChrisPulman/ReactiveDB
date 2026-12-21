// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Verifies exact extended function results survive journal replay and checkpoints.</summary>
public sealed class SqlExtendedFunctionStorageTests
{
    /// <summary>The exact factorial of forty, beyond the signed 128-bit range.</summary>
    private const string FactorialValue = "815915283247897734345611269596115894272000000000";

    /// <summary>The exact central binomial coefficient for one hundred.</summary>
    private const string BinomialValue = "100891344545564193334812497256";

    /// <summary>The binomial coefficient rounded to the nearest hundred.</summary>
    private const string RoundedValue = "100891344545564193334812497300";

    /// <summary>An unsigned value whose high bit cannot fit in a signed 128-bit integer.</summary>
    private const string UnsignedValue = "170141183460469231731687303715884105728";

    /// <summary>Persists SQL function results and checks both recovery paths without narrowing.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ExactResultsSurviveReplayAndCheckpoint()
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "extended-functions.dbrx");
        var token = CancellationToken.None;
        try
        {
            await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
            {
                const string create = "CREATE TABLE exact_results (category INTEGER, factorial_value BIGNUM, binomial_value BIGNUM, rounded_value BIGNUM, gcd_value UHUGEINT, lcm_value UHUGEINT)";
                const string insert = "INSERT INTO exact_results VALUES (1, factorial(40::BIGNUM), binom(100::BIGNUM, 50::BIGNUM), "
                    + $"round(binom(100::BIGNUM, 50::BIGNUM), -2), gcd('{UnsignedValue}'::UHUGEINT, '{UnsignedValue}'::UHUGEINT), "
                    + $"lcm('{UnsignedValue}'::UHUGEINT, 2::UHUGEINT))";
                _ = await database.ExecuteSqlAsync(create, token);
                _ = await database.ExecuteSqlAsync(insert, token);
                _ = await database.ExecuteSqlAsync(insert, token);
                await CheckAsync(database);
            }

            await using (var replayed = await DatabaseFile.OpenAsync(path, new(), token))
            {
                await CheckAsync(replayed);
                await replayed.CheckpointAsync(token);
            }

            await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
            await CheckAsync(restored);
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }

    /// <summary>Checks stored cells and functions over grouped stored values with exact CLR types.</summary>
    /// <param name="database">The store to inspect.</param>
    /// <returns>Assertion completion.</returns>
    private static async Task CheckAsync(DatabaseFile database)
    {
        var token = CancellationToken.None;
        var rows = await database.Current.QuerySql("SELECT factorial_value, binomial_value, rounded_value, gcd_value, lcm_value FROM exact_results", token).ToArrayAsync(token);
        const int expectedCount = 2;
        await Assert.That(rows.Length).IsEqualTo(expectedCount);
        var factorial = BigInteger.Parse(FactorialValue, CultureInfo.InvariantCulture);
        var binomial = BigInteger.Parse(BinomialValue, CultureInfo.InvariantCulture);
        var rounded = BigInteger.Parse(RoundedValue, CultureInfo.InvariantCulture);
        var unsigned = UInt128.Parse(UnsignedValue, CultureInfo.InvariantCulture);
        foreach (var row in rows)
        {
            await Assert.That(row["factorial_value"]).IsTypeOf<BigInteger>();
            await Assert.That(row["factorial_value"]).IsEqualTo(factorial);
            await Assert.That(row["binomial_value"]).IsTypeOf<BigInteger>();
            await Assert.That(row["binomial_value"]).IsEqualTo(binomial);
            await Assert.That(row["rounded_value"]).IsTypeOf<BigInteger>();
            await Assert.That(row["rounded_value"]).IsEqualTo(rounded);
            await Assert.That(row["gcd_value"]).IsTypeOf<UInt128>();
            await Assert.That(row["gcd_value"]).IsEqualTo(unsigned);
            await Assert.That(row["lcm_value"]).IsTypeOf<UInt128>();
            await Assert.That(row["lcm_value"]).IsEqualTo(unsigned);
        }

        const string groupedSql = "SELECT max(factorial_value) AS f, round(max(binomial_value), -2) AS r, "
            + "gcd(max(gcd_value), max(lcm_value)) AS g, lcm(max(gcd_value), max(lcm_value)) AS l FROM exact_results GROUP BY category";
        var grouped = await database.Current.QuerySql(groupedSql, token).SingleAsync(token);
        await Assert.That(grouped["f"]).IsTypeOf<BigInteger>();
        await Assert.That(grouped["f"]).IsEqualTo(factorial);
        await Assert.That(grouped["r"]).IsTypeOf<BigInteger>();
        await Assert.That(grouped["r"]).IsEqualTo(rounded);
        await Assert.That(grouped["g"]).IsTypeOf<UInt128>();
        await Assert.That(grouped["g"]).IsEqualTo(unsigned);
        await Assert.That(grouped["l"]).IsTypeOf<UInt128>();
        await Assert.That(grouped["l"]).IsEqualTo(unsigned);
    }
}
