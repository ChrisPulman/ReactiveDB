// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies durable high-bit integer results.</summary>
public sealed class WideBitRecoveryTests
{
    /// <summary>The unsigned high bit.</summary>
    private const string UnsignedHigh = "170141183460469231731687303715884105728";

    /// <summary>A bit beyond the fixed-width integer range.</summary>
    private const string BigHigh = "340282366920938463463374607431768211456";

    /// <summary>Restores computed bitwise values through journal and checkpoint recovery.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task ComputedValuesSurviveRecovery()
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "wide-bits.dbrx");
        var token = CancellationToken.None;
        try
        {
            await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
            {
                _ = await database.ExecuteSqlAsync("CREATE TABLE wide_bits (u UHUGEINT, b BIGNUM)", token);
                _ = await database.ExecuteSqlAsync(
                    $"INSERT INTO wide_bits SELECT ('{UnsignedHigh}'::UHUGEINT | '3'::UHUGEINT) & ~'3'::UHUGEINT, "
                    + $"xor('{BigHigh}'::BIGNUM | '7'::BIGNUM, '7'::BIGNUM)",
                    token);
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

    /// <summary>Checks exact recovered values and their declared types.</summary>
    /// <param name="database">The reopened database.</param>
    /// <returns>The assertion task.</returns>
    private static async Task CheckAsync(DatabaseFile database)
    {
        var row = await database.Current.QuerySql("SELECT u::TEXT AS u, b::TEXT AS b, typeof(u) AS ut, typeof(b) AS bt FROM wide_bits", CancellationToken.None).SingleAsync();
        await Assert.That(row["u"]).IsEqualTo(UnsignedHigh);
        await Assert.That(row["b"]).IsEqualTo(BigHigh);
        await Assert.That(row["ut"]).IsEqualTo("UHUGEINT");
        await Assert.That(row["bt"]).IsEqualTo("BIGNUM");
    }
}
