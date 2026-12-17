// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Verifies SQL checkpoint publication and recovery.</summary>
public sealed class SqlCheckpointTests
{
    /// <summary>Checkpoints do not create a commit and recovered data includes subsequent journal entries.</summary>
    /// <param name="sql">Checkpoint spelling.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments("CHECKPOINT")]
    [Arguments(" \tforce\ncheckpoint ; ")]
    public async Task CheckpointPublishesAndRecovers(string sql)
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "checkpoint.dbrx");
        try
        {
            await using (var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                await Assert.That(await database.ExecuteSqlAsync(sql, CancellationToken.None)).IsEqualTo(0L);
                await Assert.That(database.Current.Version).IsEqualTo(0L);
                _ = await database.ExecuteSqlAsync("CREATE TABLE items (id INTEGER PRIMARY KEY)", CancellationToken.None);
                _ = await database.ExecuteSqlAsync("INSERT INTO items VALUES (1)", CancellationToken.None);
                var version = database.Current.Version;
                await Assert.That(Directory.GetFiles($"{path}.wal", "*.wal").Length).IsGreaterThan(0);
                await Assert.That(await database.ExecuteSqlAsync(sql, CancellationToken.None)).IsEqualTo(0L);
                await Assert.That(database.Current.Version).IsEqualTo(version);
                await Assert.That(Directory.GetFiles($"{path}.wal", "*.wal")).IsEmpty();
                _ = await database.ExecuteSqlAsync("INSERT INTO items VALUES (2)", CancellationToken.None);
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            var count = await reopened.Current.QuerySql("SELECT COUNT(*) AS n FROM items", CancellationToken.None).SingleAsync();
            const long expected = 2;
            await Assert.That(count["n"]).IsEqualTo(expected);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Rejects partial commands and honors cancellation and disposal.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    public async Task ValidatesBoundariesAndLifetime()
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "checkpoint.dbrx");
        try
        {
            var database = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            foreach (var sql in new[] { "CHECKPOINT extra", "CHECKPOINT; CHECKPOINT", "CHECKPOINT; ;", "FORCECHECKPOINT", "FORCE CHECKPOINTED" })
            {
                await Assert.That(async () => await database.ExecuteSqlAsync(sql, CancellationToken.None)).Throws<FormatException>();
            }

            await Assert.That(async () => await database.ExecuteSqlAsync(null!, CancellationToken.None)).Throws<ArgumentNullException>();
            using var cancelled = new CancellationTokenSource();
            await cancelled.CancelAsync();
            await Assert.That(async () => await database.ExecuteSqlAsync("CHECKPOINT", cancelled.Token)).Throws<OperationCanceledException>();
            await database.DisposeAsync();
            await Assert.That(async () => await database.ExecuteSqlAsync("CHECKPOINT", CancellationToken.None)).Throws<ObjectDisposedException>();
        }
        finally
        {
            directory.Delete(true);
        }
    }
}
