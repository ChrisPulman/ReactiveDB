// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks persisted IEEE signed zeros and neighboring subnormal values.</summary>
public sealed class IeeePersistenceTests
{
    /// <summary>Canonical single-precision SQL type name.</summary>
    private const string FloatType = "FLOAT";

    /// <summary>Canonical double-precision SQL type name.</summary>
    private const string DoubleType = "DOUBLE";

    /// <summary>Materializes unary negation and adjacent floating-point values.</summary>
    private const string Create = "CREATE TABLE saved AS SELECT "
        + "-CAST(0 AS FLOAT) AS fzero, -CAST(0 AS DOUBLE) AS dzero, "
        + "nextafter(CAST(0 AS FLOAT), CAST(1 AS FLOAT)) AS fnext, "
        + "nextafter(CAST(0 AS DOUBLE), CAST(1 AS DOUBLE)) AS dnext, "
        + "-nextafter(CAST(0 AS FLOAT), CAST(1 AS FLOAT)) AS fnegative, "
        + "-nextafter(CAST(0 AS DOUBLE), CAST(1 AS DOUBLE)) AS dnegative";

    /// <summary>Reads persisted values and their SQL types.</summary>
    private const string Query = "SELECT fzero, dzero, fnext, dnext, fnegative, dnegative, "
        + "typeof(fzero) AS ft, typeof(dzero) AS dt, typeof(fnext) AS fnt, typeof(dnext) AS dnt, "
        + "typeof(fnegative) AS fnegtype, typeof(dnegative) AS dnegtype FROM saved";

    /// <summary>Preserves exact floating bits and types after journal replay and checkpoint recovery.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ReopenSignedZerosAndSubnormals()
    {
        using var root = new TransferRoot();
        var path = root.Combine("ieee-persistence.dbrx");
        var token = CancellationToken.None;
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await database.CheckpointAsync(token);
            _ = await database.ExecuteSqlAsync(Create, token);
            await VerifyAsync(database);
        }

        await using (var replayed = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await VerifyAsync(replayed);
            await replayed.CheckpointAsync(token);
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
        await VerifyAsync(restored);
    }

    /// <summary>Compares the stored CLR widths, SQL declarations and raw IEEE representations.</summary>
    /// <param name="database">Database to inspect.</param>
    /// <returns>Verification completion.</returns>
    private static async Task VerifyAsync(DatabaseFile database)
    {
        var row = await database.Current.QuerySql(Query, CancellationToken.None).SingleAsync();
        await Assert.That(BitConverter.SingleToInt32Bits((float)row["fzero"]!)).IsEqualTo(int.MinValue);
        await Assert.That(BitConverter.DoubleToInt64Bits((double)row["dzero"]!)).IsEqualTo(long.MinValue);
        await Assert.That(BitConverter.SingleToInt32Bits((float)row["fnext"]!)).IsEqualTo(1);
        await Assert.That(BitConverter.DoubleToInt64Bits((double)row["dnext"]!)).IsEqualTo(1L);
        await Assert.That(BitConverter.SingleToInt32Bits((float)row["fnegative"]!)).IsEqualTo(int.MinValue + 1);
        await Assert.That(BitConverter.DoubleToInt64Bits((double)row["dnegative"]!)).IsEqualTo(long.MinValue + 1);
        await Assert.That(row["ft"]).IsEqualTo(FloatType);
        await Assert.That(row["fnt"]).IsEqualTo(FloatType);
        await Assert.That(row["fnegtype"]).IsEqualTo(FloatType);
        await Assert.That(row["dt"]).IsEqualTo(DoubleType);
        await Assert.That(row["dnt"]).IsEqualTo(DoubleType);
        await Assert.That(row["dnegtype"]).IsEqualTo(DoubleType);
    }
}
