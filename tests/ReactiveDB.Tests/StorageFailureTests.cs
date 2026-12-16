// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks failure atomicity without filling a disk or changing host permissions.</summary>
public sealed class StorageFailureTests
{
    /// <summary>Next uncommitted insert.</summary>
    private const string Insert = "INSERT INTO items VALUES (2)";

    /// <summary>Fails a staging operation before or after a partial file is created.</summary>
    /// <param name="checkpoint">Whether to stage a checkpoint instead of an insert.</param>
    /// <param name="denied">Whether to reject file creation rather than interrupt output.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(true, true)]
    [Arguments(true, false)]
    [Arguments(false, true)]
    [Arguments(false, false)]
    public async Task StageFailure(bool checkpoint, bool denied)
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "failure.dbrx");
        try
        {
            long version;
            await using (var original = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                _ = await original.ExecuteSqlAsync("CREATE TABLE items (id INTEGER PRIMARY KEY)", CancellationToken.None);
                _ = await original.ExecuteSqlAsync("INSERT INTO items VALUES (1)", CancellationToken.None);
                version = original.Current.Version;
            }

            Exception failure = denied ? new UnauthorizedAccessException() : new IOException("Simulated disk full.");
            await using (var database = await DatabaseFile.OpenCoreAsync(path, new(), InterruptAsync, CancellationToken.None))
            {
                if (denied)
                {
                    await Assert.That(() => AttemptAsync(database, checkpoint)).Throws<UnauthorizedAccessException>();
                }
                else
                {
                    await Assert.That(() => AttemptAsync(database, checkpoint)).Throws<IOException>();
                }

                await Assert.That(database.Current.Version).IsEqualTo(version);
                await Assert.That(Directory.GetFiles(directory.FullName, "*.tmp", SearchOption.AllDirectories)).IsEmpty();
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            await Assert.That(reopened.Current.Version).IsEqualTo(version);
            var row = await reopened.Current.QuerySql("SELECT id FROM items", CancellationToken.None).SingleAsync();
            await Assert.That(row["id"]).IsEqualTo(1);
            await Assert.That(await reopened.ExecuteSqlAsync(Insert, CancellationToken.None)).IsEqualTo(1L);
            await reopened.CheckpointAsync(CancellationToken.None);

            async ValueTask InterruptAsync(string temporary, ReadOnlyMemory<byte> payload, CancellationToken token)
            {
                if (!denied)
                {
                    await File.WriteAllBytesAsync(temporary, payload[..1], token);
                }

                throw failure;
            }
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Runs the requested operation with an injected write failure.</summary>
    /// <param name="database">Open test database.</param>
    /// <param name="checkpoint">Whether to stage a checkpoint.</param>
    /// <returns>Completion.</returns>
    private static async Task AttemptAsync(DatabaseFile database, bool checkpoint)
    {
        if (checkpoint)
        {
            await database.CheckpointAsync(CancellationToken.None);
        }
        else
        {
            _ = await database.ExecuteSqlAsync(Insert, CancellationToken.None);
        }
    }
}
