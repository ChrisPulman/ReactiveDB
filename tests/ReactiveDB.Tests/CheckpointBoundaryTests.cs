// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Reconstructs restart states around checkpoint publication and journal pruning.</summary>
public sealed class CheckpointBoundaryTests
{
    /// <summary>Restarts with an old checkpoint, all covered segments or partially pruned segments.</summary>
    /// <param name="state">Publication state to reconstruct.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    public async Task RestartBoundary(int state)
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "boundary.dbrx");
        try
        {
            var version = await ReconstructAsync(path, state);
            await using (var recovered = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
            {
                await Assert.That(recovered.Current.Version).IsEqualTo(version);
                var rows = await recovered.Current.QuerySql("SELECT id FROM items ORDER BY id", CancellationToken.None).ToArrayAsync();
                const int count = 3;
                await Assert.That(rows.Length).IsEqualTo(count);
                for (var index = 0; index < rows.Length; index++)
                {
                    await Assert.That(rows[index]["id"]).IsEqualTo(index + 1);
                }

                await recovered.CheckpointAsync(CancellationToken.None);
                await Assert.That(Directory.GetFiles($"{path}.wal", "*.wal")).IsEmpty();
                _ = await recovered.ExecuteSqlAsync("INSERT INTO items VALUES (4)", CancellationToken.None);
            }

            await using var reopened = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None);
            await Assert.That(reopened.Current.Version).IsEqualTo(version + 1);
            var total = await reopened.Current.QuerySql("SELECT COUNT(*) AS n FROM items", CancellationToken.None).SingleAsync();
            const long expected = 4;
            await Assert.That(total["n"]).IsEqualTo(expected);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Builds a recoverable on-disk state at a checkpoint boundary.</summary>
    /// <param name="path">Database file.</param>
    /// <param name="state">Whether and how much of the checkpoint was published.</param>
    /// <returns>Last committed version.</returns>
    private static async Task<long> ReconstructAsync(string path, int state)
    {
        byte[] previous;
        byte[] checkpoint;
        long version;
        var segments = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        await using (var file = await DatabaseFile.OpenAsync(path, new(), CancellationToken.None))
        {
            _ = await file.ExecuteSqlAsync("CREATE TABLE items (id INTEGER PRIMARY KEY)", CancellationToken.None);
            previous = await File.ReadAllBytesAsync(path);
            _ = await file.ExecuteSqlAsync("INSERT INTO items VALUES (1)", CancellationToken.None);
            _ = await file.ExecuteSqlAsync("INSERT INTO items VALUES (2)", CancellationToken.None);
            foreach (var name in Directory.GetFiles($"{path}.wal"))
            {
                segments.Add(name, await File.ReadAllBytesAsync(name));
            }

            await file.CheckpointAsync(CancellationToken.None);
            checkpoint = await File.ReadAllBytesAsync(path);
            _ = await file.ExecuteSqlAsync("INSERT INTO items VALUES (3)", CancellationToken.None);
            version = file.Current.Version;
        }

        await File.WriteAllBytesAsync(path, state == 0 ? previous : checkpoint);
        if (state == 0)
        {
            await File.WriteAllBytesAsync($"{path}.completed.tmp", checkpoint);
        }

        const int covered = 2;
        await Assert.That(segments.Count).IsEqualTo(covered);
        var skip = state > 1 ? 1 : 0;
        foreach (var segment in segments)
        {
            if (skip > 0)
            {
                skip--;
                continue;
            }

            await File.WriteAllBytesAsync(segment.Key, segment.Value);
        }

        return version;
    }
}
