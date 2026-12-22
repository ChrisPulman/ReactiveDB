// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks exact nested wide integers across journal and checkpoint recovery.</summary>
public sealed class NumericNestedRecoveryTests
{
    /// <summary>Largest unsigned 128-bit value.</summary>
    private const string UnsignedMaximum = "340282366920938463463374607431768211455";

    /// <summary>Negative arbitrary precision value beyond 128-bit storage.</summary>
    private const string ArbitraryValue = "-123456789012345678901234567890123456789012345678901234567890";

    /// <summary>Preserves list values and nullable struct members after checkpoint reopening.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task NestedWideIntegersSurviveRecovery()
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "nested.dbrx");
        try
        {
            await using (var opened = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                _ = await opened.ExecuteSqlAsync("CREATE TABLE fixture (id INTEGER PRIMARY KEY, u UHUGEINT[], b BIGNUM[], s STRUCT(u UHUGEINT, b BIGNUM, missing BIGNUM))", CancellationToken.None);
                const string insert = $"INSERT INTO fixture VALUES (1, CAST(['{UnsignedMaximum}',NULL] AS UHUGEINT[]), "
                    + $"CAST(['{ArbitraryValue}',NULL] AS BIGNUM[]), STRUCT_PACK(u := CAST('{UnsignedMaximum}' AS UHUGEINT), "
                    + $"b := CAST('{ArbitraryValue}' AS BIGNUM), missing := CAST(NULL AS BIGNUM)))";
                _ = await opened.ExecuteSqlAsync(insert, CancellationToken.None);
            }

            await using (var replayed = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                await VerifyAsync(replayed.Current);
                await replayed.CheckpointAsync(CancellationToken.None);
            }

            await using var recovered = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            await VerifyAsync(recovered.Current);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Checks values, runtime types and null members in a recovered snapshot.</summary>
    /// <param name="snapshot">Recovered database snapshot.</param>
    /// <returns>Verification completion.</returns>
    private static async Task VerifyAsync(DatabaseSnapshot snapshot)
    {
        const string select = "SELECT u[1] AS uv, b[1] AS bv, s.u AS su, s.b AS sb, u[2] AS un, b[2] AS bn, s.missing AS sn FROM fixture WHERE id = 1";
        var row = await snapshot.QuerySql(select, CancellationToken.None).SingleAsync();
        var unsigned = UInt128.Parse(UnsignedMaximum, System.Globalization.CultureInfo.InvariantCulture);
        var arbitrary = System.Numerics.BigInteger.Parse(ArbitraryValue, System.Globalization.CultureInfo.InvariantCulture);
        await Assert.That(row["uv"]).IsEqualTo((object)unsigned);
        await Assert.That(row["su"]).IsEqualTo((object)unsigned);
        await Assert.That(row["bv"]).IsEqualTo((object)arbitrary);
        await Assert.That(row["sb"]).IsEqualTo((object)arbitrary);
        await Assert.That(row["un"]).IsNull();
        await Assert.That(row["bn"]).IsNull();
        await Assert.That(row["sn"]).IsNull();
    }
}
