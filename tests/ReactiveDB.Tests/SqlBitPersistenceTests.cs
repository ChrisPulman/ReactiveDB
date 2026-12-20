// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Exercises durable packed bit SQL values.</summary>
public sealed class SqlBitPersistenceTests
{
    /// <summary>Expected surviving rows.</summary>
    private const int RowCount = 3;

    /// <summary>Partial-byte bit length.</summary>
    private const int BitLength = 9;

    /// <summary>Updates, deletes, nulls and defaults survive journal replay and checkpoint recovery.</summary>
    /// <returns>The test task.</returns>
    [Test]
    public async Task BitColumnsSurviveReplayAndCheckpoint()
    {
        var directory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        _ = Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "bits.dbrx");
        var token = CancellationToken.None;
        try
        {
            await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
            {
                _ = await database.ExecuteSqlAsync("CREATE TABLE bits (id INT PRIMARY KEY, value BIT DEFAULT CAST('000000001' AS BIT))", token);
                _ = await database.ExecuteSqlAsync("INSERT INTO bits VALUES (1, CAST('1' AS BIT)), (2, NULL), (3, CAST('111' AS BIT))", token);
                await database.CheckpointAsync(token);
                _ = await database.ExecuteSqlAsync("UPDATE bits SET value = CAST('000000001' AS BIT) WHERE id = 1", token);
                _ = await database.ExecuteSqlAsync("DELETE FROM bits WHERE id = 3", token);
                _ = await database.ExecuteSqlAsync("INSERT INTO bits (id) VALUES (4)", token);
            }

            await using (var database = await DatabaseFile.OpenAsync(path, new(), token))
            {
                await AssertRowsAsync(database);
                _ = await database.ExecuteSqlAsync("INSERT INTO bits (id) VALUES (5)", token);
                _ = await database.ExecuteSqlAsync("DELETE FROM bits WHERE id = 4", token);
                await database.CheckpointAsync(token);
            }

            await using var restored = await DatabaseFile.OpenAsync(path, new(), token);
            await AssertRowsAsync(restored);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    /// <summary>Checks typed values, nulls and exact logical lengths in deterministic order.</summary>
    /// <param name="database">The reopened database.</param>
    /// <returns>The assertion task.</returns>
    private static async Task AssertRowsAsync(DatabaseFile database)
    {
        var rows = await database.Current.QuerySql("SELECT value, BIT_LENGTH(value) AS length FROM bits ORDER BY id", CancellationToken.None).ToArrayAsync();
        await Assert.That(rows.Length).IsEqualTo(RowCount);
        await Assert.That(rows[0]["value"]).IsEqualTo(BitString.Parse("000000001"));
        await Assert.That(rows[0]["length"]).IsEqualTo((long)BitLength);
        await Assert.That(rows[1]["value"]).IsNull();
        await Assert.That(rows[1]["length"]).IsNull();
        await Assert.That(rows[2]["value"]).IsEqualTo(BitString.Parse("000000001"));
        await Assert.That(rows[2]["length"]).IsEqualTo((long)BitLength);
    }
}
