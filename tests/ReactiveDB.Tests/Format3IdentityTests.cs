// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Security.Cryptography;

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

    /// <summary>Takes the identity from a valid slot 1 rather than the unchecked bytes of a torn or zeroed slot 0.</summary>
    /// <param name="zeroed">Whether slot 0 is fully zeroed instead of torn.</param>
    /// <returns>Assertion completion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task TornSlotZeroPreservesSelectedSlotOneIdentity(bool zeroed)
    {
        var directory = Directory.CreateTempSubdirectory();
        var path = Path.Combine(directory.FullName, "torn.dbrx");
        var schema = new DatabaseSchema().Register(Items, StorageJsonContext.Default.Int32Array);
        try
        {
            await using (var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
            {
                await InsertAsync(database);
                await database.CheckpointFormat3Async(CancellationToken.None);
            }

            var identity = await IdentityAsync(path);
            var decoy = Guid.NewGuid();
            await TearSlotZeroAsync(path, decoy, zeroed);
            var torn = await File.ReadAllBytesAsync(path);
            await Assert.That(new Guid(torn.AsSpan(IdentityOffset, GuidSize))).IsEqualTo(zeroed ? Guid.Empty : decoy);
            await Assert.That(HasDigest(torn[..PageSize], SuperblockDigestOffset)).IsFalse();
            await Assert.That(await IdentityAsync(path)).IsEqualTo(identity);
            await using (var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
            {
                await InsertAsync(database);
                await database.CheckpointFormat3Async(CancellationToken.None);
            }

            await Assert.That(await IdentityAsync(path)).IsEqualTo(identity);
            await using (var database = await DatabaseFile.OpenAsync(path, schema, CancellationToken.None))
            {
                await Assert.That(database.Current.Open(Items).Current.Rows.Count).IsEqualTo((int)database.Current.Version);
                await database.CheckpointFormat3Async(CancellationToken.None);
            }

            await Assert.That(await IdentityAsync(path)).IsEqualTo(identity);
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Promotes a copy of slot 0 to a newer slot 1, then tears slot 0 with a decoy identity and a stale digest.</summary>
    /// <param name="path">Generation 3 file.</param>
    /// <param name="decoy">Identity written only into the torn slot.</param>
    /// <param name="zeroed">Whether to zero slot 0 entirely.</param>
    /// <returns>Completion of the rewrite.</returns>
    private static async Task TearSlotZeroAsync(string path, Guid decoy, bool zeroed)
    {
        var bytes = await File.ReadAllBytesAsync(path);
        var slot = bytes.AsSpan(PageSize, PageSize);
        bytes.AsSpan(0, PageSize).CopyTo(slot);
        BinaryPrimitives.WriteUInt64LittleEndian(slot[GenerationOffset..], CheckpointPageChain.InitialGeneration + 1);
        var digest = slot.Slice(SuperblockDigestOffset, SHA256.HashSizeInBytes);
        digest.Clear();
        Span<byte> actual = stackalloc byte[SHA256.HashSizeInBytes];
        _ = SHA256.HashData(slot, actual);
        actual.CopyTo(digest);
        _ = decoy.TryWriteBytes(bytes.AsSpan(IdentityOffset));
        if (zeroed)
        {
            bytes.AsSpan(0, PageSize).Clear();
        }

        await File.WriteAllBytesAsync(path, bytes);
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
