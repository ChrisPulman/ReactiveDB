// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB.Tests;

/// <summary>Verifies digit-limit failures and durable BIGNUM values.</summary>
public sealed class BigLimitRecoveryTests
{
    /// <summary>First excluded.</summary>
    private const int FirstExcluded = 1000;

    /// <summary>Pair count.</summary>
    private const int PairCount = 2;

    /// <summary>Stored value.</summary>
    private const int StoredValue = 12_345;

    /// <summary>Value column.</summary>
    private const string ValueColumn = "value";

    /// <summary>Rolls back writes on overflow, preserves existing values and restores the default limit on reopen.</summary>
    /// <param name="checkpoint">Whether to checkpoint the existing value before reopening.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task OverflowRollsBackAndReopenRestoresDefault(bool checkpoint)
    {
        var directory = Directory.CreateTempSubdirectory();
        var token = CancellationToken.None;
        try
        {
            var path = Path.Combine(directory.FullName, "bignum.dbrx");
            await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
            {
                _ = await database.ExecuteSqlAsync("CREATE TABLE numbers (id INTEGER PRIMARY KEY, value BIGNUM)", token);
                _ = await database.ExecuteSqlAsync("INSERT INTO numbers VALUES (1, '12345'::BIGNUM)", token);
                if (checkpoint)
                {
                    await database.CheckpointAsync(token);
                }

                _ = await database.ExecuteSqlAsync("SET bignum_max_digits = 3", token);
                var original = await database.Current.QuerySql("SELECT value FROM numbers WHERE id = 1", token).SingleAsync();
                await Assert.That(original[ValueColumn]).IsEqualTo(new BigInteger(StoredValue));

                await Assert.That(async () => await database.WriteAsync(
                    static async (transaction, cancellationToken) =>
                    {
                        _ = await transaction.ExecuteSqlAsync("INSERT INTO numbers VALUES (2, '123'::BIGNUM)", cancellationToken);
                        _ = await transaction.ExecuteSqlAsync("INSERT INTO numbers VALUES (3, '999'::BIGNUM + 1)", cancellationToken);
                    },
                    token)).Throws<OverflowException>();

                var rows = await database.Current.QuerySql("SELECT id, value FROM numbers ORDER BY id", token).ToArrayAsync();
                await Assert.That(rows.Length).IsEqualTo(1);
                await Assert.That(rows[0][ValueColumn]).IsEqualTo(new BigInteger(StoredValue));
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, new(), token);
            _ = await reopened.ExecuteSqlAsync("INSERT INTO numbers VALUES (4, '999'::BIGNUM + 1)", token);
            var recovered = await reopened.Current.QuerySql("SELECT id, value FROM numbers ORDER BY id", token).ToArrayAsync();
            await Assert.That(recovered.Length).IsEqualTo(PairCount);
            await Assert.That(recovered[0][ValueColumn]).IsEqualTo(new BigInteger(StoredValue));
            await Assert.That(recovered[1][ValueColumn]).IsEqualTo(new BigInteger(FirstExcluded));
        }
        finally
        {
            directory.Delete(true);
        }
    }
}
