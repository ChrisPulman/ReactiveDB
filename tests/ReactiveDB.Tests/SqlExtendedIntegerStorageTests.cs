// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Verifies large SQL integers through table, checkpoint and journal paths.</summary>
public sealed class SqlExtendedIntegerStorageTests
{
    /// <summary>Unsigned boundary outside the signed 128-bit range.</summary>
    private const string Maximum = "340282366920938463463374607431768211455";

    /// <summary>Negative value wider than 128 bits.</summary>
    private const string Negative = "-1000000000000000000000000000000000000000000000000";

    /// <summary>Replays an update against an extreme primary key and reopens a compacted table.</summary>
    /// <param name="checkpoint">Whether to checkpoint before applying the update.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task FileRoundTrip(bool checkpoint)
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "integers.dbrx");
            var token = CancellationToken.None;
            await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
            {
                _ = await database.ExecuteSqlAsync("CREATE TABLE samples (id UHUGEINT PRIMARY KEY, reading BIGNUM)", token);
                _ = await database.ExecuteSqlAsync($"INSERT INTO samples VALUES ('{Maximum}', '{Negative}')", token);
                if (checkpoint)
                {
                    await database.CheckpointAsync(token);
                }

                _ = await database.ExecuteSqlAsync($"UPDATE samples SET reading = reading + 1 WHERE id = '{Maximum}'::UINT128", token);
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, new(), token);
            var result = await reopened.Current.QuerySql("SELECT id, reading FROM samples", token).SingleAsync();
            await Assert.That(result["id"]).IsEqualTo(UInt128.MaxValue);
            await Assert.That(result["reading"]).IsEqualTo(BigInteger.Parse(Negative, CultureInfo.InvariantCulture) + BigInteger.One);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Resolves common integer types without sacrificing the unsigned high bit.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task CommonType()
    {
        const string big = "BIGNUM";
        const string wide = "UHUGEINT";
        await Assert.That(SqlLogicalType.Parse("UINT128").Name).IsEqualTo(wide);
        await Assert.That(SqlLogicalType.Parse(big).Name).IsEqualTo(big);
        await Assert.That(SqlSetType.Common(wide, "UBIGINT")).IsEqualTo(wide);
        await Assert.That(SqlSetType.Common(wide, "HUGEINT")).IsEqualTo(big);
        await Assert.That(SqlSetType.Common(big, "INTEGER")).IsEqualTo(big);
        await Assert.That(SqlSetType.Common("BIGINT", big)).IsEqualTo(big);
        await Assert.That(SqlSetType.Common("DECIMAL(9,2)", big)).IsEqualTo("DECIMAL(38,2)");
    }
}
