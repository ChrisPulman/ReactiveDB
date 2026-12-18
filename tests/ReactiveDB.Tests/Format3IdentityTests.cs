// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using static ReactiveDB.CheckpointPageFile;

namespace ReactiveDB.Tests;

/// <summary>Validates the generation 3 superblock database identity across checkpoints and reopen.</summary>
public sealed class Format3IdentityTests
{
    /// <summary>Persisted table definition.</summary>
    private static readonly TableDefinition<int, int> Items = new("items", static row => row);

    /// <summary>Keeps the selected identity across consecutive, concurrent and reopened checkpoints.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task IdentityIsStableAcrossCheckpointsAndReopen()
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "identity.dbrx");
        var schema = new DatabaseSchema().Register(Items, StorageJsonContext.Default.Int32Array);
        try
        {
            Guid first;
            await using (var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
            {
                await InsertAsync(database);
                await database.CheckpointFormat3Async(CancellationToken.None);
                first = await IdentityAsync(path);
                await Assert.That(first).IsNotEqualTo(Guid.Empty);
                await InsertAsync(database);
                await database.CheckpointFormat3Async(CancellationToken.None);
                await Assert.That(await IdentityAsync(path)).IsEqualTo(first);
                await InsertAsync(database);
                await Task.WhenAll(database.CheckpointFormat3Async(CancellationToken.None).AsTask(), database.CheckpointFormat3Async(CancellationToken.None).AsTask());
                await Assert.That(await IdentityAsync(path)).IsEqualTo(first);
            }

            await using (var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
            {
                await InsertAsync(database);
                await database.CheckpointFormat3Async(CancellationToken.None);
                await Assert.That(database.Current.Open(Items).Current.Rows.Count).IsEqualTo((int)database.Current.Version);
            }

            await Assert.That(await IdentityAsync(path)).IsEqualTo(first);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Assigns different identities to independently created databases.</summary>
    /// <returns>Assertion completion.</returns>
    [Test]
    public async Task IndependentDatabasesHaveDistinctIdentities()
    {
        var directory = Directory.CreateTempSubdirectory();
        var schema = new DatabaseSchema().Register(Items, StorageJsonContext.Default.Int32Array);
        try
        {
            var left = Path.Combine(directory.FullName, "left.dbrx");
            var right = Path.Combine(directory.FullName, "right.dbrx");
            foreach (var path in new[] { left, right })
            {
                await using var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None);
                await InsertAsync(database);
                await database.CheckpointFormat3Async(CancellationToken.None);
            }

            await Assert.That(await IdentityAsync(left)).IsNotEqualTo(await IdentityAsync(right));
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Commits one row.</summary>
    /// <param name="database">Open database.</param>
    /// <returns>Completion of the commit.</returns>
    private static async Task InsertAsync(DatabaseFile database) =>
        _ = await database.WriteAsync(
            static async (transaction, token) => _ = await (transaction.Basis.Version == 0 ? transaction.Create(Items) : transaction.Open(Items)).InsertAsync([(int)transaction.Basis.Version], token),
            CancellationToken.None);

    /// <summary>Reads the identity of the selected superblock slot.</summary>
    /// <param name="path">Generation 3 file.</param>
    /// <returns>Raw selected header identity.</returns>
    private static async Task<Guid> IdentityAsync(string path)
    {
        var bytes = await File.ReadAllBytesAsync(path);
        var selected = Select(bytes[..PageSize], bytes[PageSize..((int)FirstDataPage * PageSize)], (ulong)(bytes.Length / PageSize));
        return new(selected.AsSpan(IdentityOffset, GuidSize));
    }
}
