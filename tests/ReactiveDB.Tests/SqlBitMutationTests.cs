// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies durable SQL mutations using packed bit operators.</summary>
public sealed class SqlBitMutationTests
{
    /// <summary>Updated column.</summary>
    private const string ValueColumn = "value";

    /// <summary>Rolls back a width error and replays a committed bit update.</summary>
    /// <param name="checkpoint">Whether to checkpoint before the updates.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task BitUpdatesSurviveReopen(bool checkpoint)
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "bits.dbrx");
            var token = CancellationToken.None;
            await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
            {
                _ = await database.ExecuteSqlAsync("CREATE TABLE bits (id INT PRIMARY KEY, value BIT)", token);
                _ = await database.ExecuteSqlAsync("INSERT INTO bits VALUES (1, CAST('101000001' AS BIT)), (2, CAST('111000111' AS BIT))", token);
                if (checkpoint)
                {
                    await database.CheckpointAsync(token);
                }

                var version = database.Current.Version;
                await Assert.That(async () => await database.WriteAsync(
                    static async (transaction, cancellationToken) =>
                    {
                        _ = await transaction.ExecuteSqlAsync("UPDATE bits SET value = ~value WHERE id = 1", cancellationToken);
                        _ = await transaction.ExecuteSqlAsync("UPDATE bits SET value = value & CAST('1' AS BIT) WHERE id = 2", cancellationToken);
                    },
                    token)).Throws<FormatException>();
                await Assert.That(database.Current.Version).IsEqualTo(version);
                await AssertRowsAsync(database);

                await Assert.That(await database.ExecuteSqlAsync("UPDATE bits SET value = XOR(value, CAST('001111000' AS BIT)) << 1 WHERE id = 1", token)).IsEqualTo(1L);
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, new(), token);
            var updated = await reopened.Current.QuerySql("SELECT value FROM bits WHERE id = 1", token).SingleAsync();
            await Assert.That(updated[ValueColumn]).IsEqualTo(BitString.Parse("001110010"));
            var untouched = await reopened.Current.QuerySql("SELECT value FROM bits WHERE id = 2", token).SingleAsync();
            await Assert.That(untouched[ValueColumn]).IsEqualTo(BitString.Parse("111000111"));
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Checks that the failed transaction retained both original rows.</summary>
    /// <param name="database">The database to query.</param>
    /// <returns>The assertion task.</returns>
    private static async Task AssertRowsAsync(DatabaseFile database)
    {
        var rows = await database.Current.QuerySql("SELECT value FROM bits ORDER BY id", CancellationToken.None).ToArrayAsync();
        const int rowCount = 2;
        await Assert.That(rows.Length).IsEqualTo(rowCount);
        await Assert.That(rows[0][ValueColumn]).IsEqualTo(BitString.Parse("101000001"));
        await Assert.That(rows[1][ValueColumn]).IsEqualTo(BitString.Parse("111000111"));
    }
}
