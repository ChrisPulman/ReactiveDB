// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Checks durable mixed wide-integer arithmetic followed by further SQL calculations.</summary>
public sealed class NumericPersistenceTests
{
    /// <summary>Magnitude exceeding the unsigned 128-bit range.</summary>
    private const string BigSeed = "10000000000000000000000000000000000000000";

    /// <summary>Unsigned input exceeding the unsigned 64-bit range.</summary>
    private const string UnsignedSeed = "18446744073709551616";

    /// <summary>Unsigned computed result beyond ordinary integral ranges.</summary>
    private const string UnsignedResult = "36893488147419103232";

    /// <summary>Computed wide values survive journal replay and checkpoint recovery with exact types.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task MixedComputedResultsRecoverAndRemainArithmeticOperands()
    {
        using var root = new TransferRoot();
        var path = root.Combine("numeric-results.dbrx");
        var token = CancellationToken.None;
        await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await database.CheckpointAsync(token);
            _ = await database.ExecuteSqlAsync("CREATE TABLE numbers (b BIGNUM, u UHUGEINT)", token);
            const string sql = $"INSERT INTO numbers SELECT '{BigSeed}'::BIGNUM + '{UnsignedSeed}'::UHUGEINT, '{UnsignedSeed}'::UHUGEINT * 2";
            _ = await database.ExecuteSqlAsync(sql, token);
            await VerifyAsync(database);
        }

        await using (var replayed = await DatabaseFile.OpenAsync(path, new(), token))
        {
            await VerifyAsync(replayed);
            _ = await replayed.ExecuteSqlAsync($"UPDATE numbers SET b = b - '{UnsignedSeed}'::UHUGEINT, u = u // 2", token);
            var updated = await replayed.Current.QuerySql("SELECT b::VARCHAR AS b, u::VARCHAR AS u FROM numbers", token).SingleAsync();
            await Assert.That(updated["b"]).IsEqualTo(BigSeed);
            await Assert.That(updated["u"]).IsEqualTo(UnsignedSeed);
            await replayed.CheckpointAsync(token);
        }

        await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
        var row = await restored.Current.QuerySql("SELECT (b + u - u)::VARCHAR AS b, (u * 2)::VARCHAR AS u FROM numbers", token).SingleAsync();
        await Assert.That(row["b"]).IsEqualTo(BigSeed);
        await Assert.That(row["u"]).IsEqualTo(UnsignedResult);
    }

    /// <summary>Checks exact values, declared result types and arithmetic after reopen.</summary>
    /// <param name="database">Durable database.</param>
    /// <returns>Test completion.</returns>
    private static async Task VerifyAsync(DatabaseFile database)
    {
        var expectedValue = BigInteger.Parse(BigSeed, CultureInfo.InvariantCulture) + BigInteger.Parse(UnsignedSeed, CultureInfo.InvariantCulture);
        var expected = expectedValue.ToString(CultureInfo.InvariantCulture);
        const string sql = "SELECT b::VARCHAR AS b, u::VARCHAR AS u, TYPEOF(b) AS bt, TYPEOF(u) AS ut, (b - u // 2)::VARCHAR AS recovered FROM numbers";
        var row = await database.Current.QuerySql(sql, CancellationToken.None).SingleAsync();
        await Assert.That(row["b"]).IsEqualTo(expected);
        await Assert.That(row["u"]).IsEqualTo(UnsignedResult);
        await Assert.That(row["bt"]).IsEqualTo("BIGNUM");
        await Assert.That(row["ut"]).IsEqualTo("UHUGEINT");
        await Assert.That(row["recovered"]).IsEqualTo(BigSeed);
    }
}
