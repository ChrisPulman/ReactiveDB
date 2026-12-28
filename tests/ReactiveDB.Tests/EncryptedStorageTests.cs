// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Verifies encrypted database files from creation to reopening (SEC-06).</summary>
public sealed class EncryptedStorageTests
{
    /// <summary>Row added after a checkpoint.</summary>
    private const int LaterRow = 1000;

    /// <summary>Rows that need several write batches.</summary>
    private const int LargeRows = 20_000;

    /// <summary>Recovers a checkpoint and its journal in every format and leaves no plaintext on disk.</summary>
    /// <param name="layout">Checkpoint format.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments((int)CheckpointLayout.Legacy)]
    [Arguments((int)CheckpointLayout.Paged)]
    [Arguments((int)CheckpointLayout.Format3)]
    public async Task EveryFormatRoundTripsWithoutPlaintext(int layout)
    {
        using var fixture = new EncryptedFixture();
        using var ring = EncryptedFixture.Ring();
        await using (var database = await EncryptedFixture.OpenAsync(fixture.Database, ring))
        {
            await EncryptedFixture.SeedAsync(database);
            await EncryptedFixture.CheckpointAsync(database, layout);
            await EncryptedFixture.CheckpointAsync(database, layout);
            await EncryptedFixture.InsertAsync(database, LaterRow);
            await Assert.That(database.EncryptionStatus!.Value.KeyId).IsEqualTo(EncryptedFixture.FirstKey);
            await Assert.That(database.EncryptionStatus.Value.EnvelopeRevision).IsEqualTo(1L);
            await Assert.That(database.EncryptionStatus.Value.RotationPending).IsFalse();
            var report = await database.Current.QuerySql("PRAGMA metadata_info", CancellationToken.None).ToArrayAsync();
            await Assert.That(report[0].Values).Contains("Encrypted");
        }

        var files = fixture.Files();
        const int checkpointAndSegment = 2;
        await Assert.That(files.Length).IsEqualTo(checkpointAndSegment);
        foreach (var file in files)
        {
            await Assert.That(EncryptedFixture.Leaks(await File.ReadAllBytesAsync(file))).IsFalse();
        }

        await using var reopened = await EncryptedFixture.OpenAsync(fixture.Database, ring);
        await Assert.That(await EncryptedFixture.CountAsync(reopened.Current)).IsEqualTo(EncryptedFixture.SeededRows + 1);
        const long generations = 3;
        await Assert.That(reopened.EncryptionStatus!.Value.Generation).IsEqualTo(generations);
    }

    /// <summary>Recovers content that is larger than one write batch.</summary>
    /// <param name="layout">Checkpoint format.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments((int)CheckpointLayout.Legacy)]
    [Arguments((int)CheckpointLayout.Format3)]
    public async Task LargeContentUsesSeveralBatches(int layout)
    {
        using var fixture = new EncryptedFixture();
        using var ring = EncryptedFixture.Ring();
        await using (var database = await EncryptedFixture.OpenAsync(fixture.Database, ring))
        {
            await EncryptedFixture.SeedAsync(database);
            _ = await database.ExecuteSqlAsync($"INSERT INTO secrets SELECT i, '{EncryptedFixture.Marker}-' || i FROM range({LaterRow}, {LaterRow + LargeRows}) t(i)", CancellationToken.None);
            await EncryptedFixture.CheckpointAsync(database, layout);
            await database.RotateWrappingKeyAsync(CancellationToken.None);
        }

        await Assert.That(new FileInfo(fixture.Database).Length).IsGreaterThan(ProtectedContent.BatchSize);
        await using var reopened = await EncryptedFixture.OpenAsync(fixture.Database, ring);
        await Assert.That(await EncryptedFixture.CountAsync(reopened.Current)).IsEqualTo(EncryptedFixture.SeededRows + LargeRows);
    }

    /// <summary>Rejects a missing key, a wrong key, an unknown key and a key for a plaintext file without revealing anything.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task KeysAndFilesMustAgree()
    {
        using var fixture = new EncryptedFixture();
        using var ring = EncryptedFixture.Ring();
        using var wrong = new DatabaseKeyRing(EncryptedFixture.FirstKey, EncryptedFixture.Key(EncryptedFixture.SecondSeed));
        using var unknown = new DatabaseKeyRing(EncryptedFixture.SecondKey, EncryptedFixture.Key(EncryptedFixture.FirstSeed));
        await using (var database = await EncryptedFixture.OpenAsync(fixture.Database, ring))
        {
            await EncryptedFixture.SeedAsync(database);
        }

        var plain = Path.Combine(fixture.Root, "plain.dbrx");
        await using (var database = await EncryptedFixture.OpenAsync(plain, null))
        {
            await Assert.That(database.EncryptionStatus).IsNull();
            await EncryptedFixture.SeedAsync(database);
        }

        await RejectAsync(fixture.Database, null);
        await RejectAsync(fixture.Database, wrong);
        await RejectAsync(fixture.Database, unknown);
        await RejectAsync(plain, ring);
        var tiny = Path.Combine(fixture.Root, "tiny.dbrx");
        await File.WriteAllBytesAsync(tiny, [0]);
        await RejectAsync(tiny, ring);
        await using var reopened = await EncryptedFixture.OpenAsync(plain, null);
        await Assert.That(await EncryptedFixture.CountAsync(reopened.Current)).IsEqualTo(EncryptedFixture.SeededRows);
    }

    /// <summary>Backs up, verifies and restores through paths, streams and memory, each with matching keys only.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BackupsStayEncryptedUnlessTheHostAgrees()
    {
        using var fixture = new EncryptedFixture();
        using var ring = EncryptedFixture.Ring();
        using var other = new DatabaseKeyRing(EncryptedFixture.SecondKey, EncryptedFixture.Key(EncryptedFixture.SecondSeed));
        var backup = Path.Combine(fixture.Root, "backup.dbrx");
        await using (var database = await EncryptedFixture.OpenAsync(fixture.Database, ring))
        {
            await EncryptedFixture.SeedAsync(database);
            await EncryptedFixture.InsertAsync(database, LaterRow);
            await Assert.That(async () => await DatabaseBackup.WriteAsync(database.Current, backup, new(), CancellationToken.None)).Throws<InvalidOperationException>();
            await Assert.That(File.Exists(backup)).IsFalse();
            await DatabaseBackup.WriteAsync(database.Current, backup, new(), ring, CancellationToken.None);
        }

        var bytes = await File.ReadAllBytesAsync(backup);
        await Assert.That(EncryptedFixture.Leaks(bytes)).IsFalse();
        await Assert.That(async () => await Database.FromCheckpointAsync(bytes, new(), CancellationToken.None)).Throws<DatabaseKeyException>();
        await Assert.That(async () => await Database.FromCheckpointAsync(bytes, new(), other, CancellationToken.None)).Throws<DatabaseKeyException>();
        var memory = await Database.FromCheckpointAsync(bytes, new(), ring, CancellationToken.None);
        await Assert.That(await EncryptedFixture.CountAsync(memory.Current)).IsEqualTo(EncryptedFixture.SeededRows + 1);
        await using var stream = new MemoryStream();
        await Assert.That(async () => await DatabaseBackup.WriteToStreamAsync(memory.Current, stream, new(), CancellationToken.None)).Throws<InvalidOperationException>();
        await DatabaseBackup.WriteToStreamAsync(memory.Current, stream, new(), other, CancellationToken.None);
        stream.Position = 0;
        var restored = Path.Combine(fixture.Root, "restored.dbrx");
        await Assert.That(async () => await DatabaseRestore.RestoreAsync(stream, restored, new(), CancellationToken.None)).Throws<DatabaseKeyException>();
        stream.Position = 0;
        await Assert.That(async () => await DatabaseRestore.RestoreAsync(stream, restored, new(), ring, CancellationToken.None)).Throws<DatabaseKeyException>();
        await Assert.That(File.Exists(restored)).IsFalse();
        stream.Position = 0;
        await DatabaseRestore.RestoreAsync(stream, restored, new(), other, CancellationToken.None);
        await Assert.That(async () => await DatabaseIntegrity.CheckAsync(restored, new(), CancellationToken.None)).Throws<DatabaseKeyException>();
        await Assert.That(async () => await DatabaseIntegrity.CheckAsync(restored, new(), ring, CancellationToken.None)).Throws<DatabaseKeyException>();
        var verified = await DatabaseIntegrity.CheckAsync(restored, new(), other, CancellationToken.None);
        await Assert.That(await EncryptedFixture.CountAsync(verified)).IsEqualTo(EncryptedFixture.SeededRows + 1);
        await Assert.That(async () => await DatabaseBackup.WriteToStreamAsync(verified, stream, new(), CancellationToken.None)).Throws<InvalidOperationException>();
    }

    /// <summary>Encrypts an existing plaintext database through a protected backup.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task PlaintextDatabaseCanMoveToEncryptedStorage()
    {
        using var fixture = new EncryptedFixture();
        using var ring = EncryptedFixture.Ring();
        var plain = Path.Combine(fixture.Root, "plain.dbrx");
        await using (var database = await EncryptedFixture.OpenAsync(plain, null))
        {
            await EncryptedFixture.SeedAsync(database);
            await DatabaseBackup.WriteAsync(database.Current, fixture.Database, new(), ring, CancellationToken.None);
        }

        await Assert.That(EncryptedFixture.Leaks(await File.ReadAllBytesAsync(fixture.Database))).IsFalse();
        await using var moved = await EncryptedFixture.OpenAsync(fixture.Database, ring);
        await EncryptedFixture.InsertAsync(moved, LaterRow);
        await Assert.That(await EncryptedFixture.CountAsync(moved.Current)).IsEqualTo(EncryptedFixture.SeededRows + 1);
    }

    /// <summary>Clears the data keys when the database closes and rejects every later use.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ClosingErasesDataKeys()
    {
        using var fixture = new EncryptedFixture();
        using var ring = EncryptedFixture.Ring();
        var bytes = EncryptedFixture.Key(EncryptedFixture.FirstSeed);
        var key = new ProtectedKey(Guid.NewGuid(), bytes);
        key.Erase();
        await Assert.That(bytes.AsSpan().ContainsAnyExcept((byte)0)).IsFalse();
        await Assert.That(() => key.CopyTo(new byte[ProtectedKey.Size])).Throws<ObjectDisposedException>();

        var protection = await DatabaseProtection.CreateAsync(ring, CancellationToken.None);
        var owned = protection.Keys;
        protection.Dispose();
        await Assert.That(() => owned.Active.CopyTo(new byte[ProtectedKey.Size])).Throws<ObjectDisposedException>();
        await Assert.That(async () => await protection.WriteAsync(Stream.Null, new(ProtectedRole.Checkpoint, [new byte[EncryptedFixture.SeededRows]]), null, CancellationToken.None))
            .Throws<ObjectDisposedException>();

        var database = await EncryptedFixture.OpenAsync(fixture.Database, ring);
        await EncryptedFixture.SeedAsync(database);
        await database.DisposeAsync();
        await Assert.That(async () => await database.RotateWrappingKeyAsync(CancellationToken.None)).Throws<ObjectDisposedException>();
        await Assert.That(async () => await EncryptedFixture.InsertAsync(database, LaterRow)).Throws<ObjectDisposedException>();
    }

    /// <summary>Records storage events without key material or stored text.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task LogsContainNoSecrets()
    {
        using var fixture = new EncryptedFixture();
        using var ring = EncryptedFixture.BothKeys();
        var logs = Directory.CreateDirectory(Path.Combine(fixture.Root, "logs")).FullName;
        await using (var database = await EncryptedFixture.OpenAsync(fixture.Database, ring))
        {
            database.Current.SetLogDirectory(logs);
            _ = await database.ExecuteBatchAsync("SET logging_storage='file'; SET logging_level='debug'; SET enable_logging=true;", CancellationToken.None);
            await EncryptedFixture.SeedAsync(database);
            await Assert.That(async () => await EncryptedFixture.InsertAsync(database, 0)).ThrowsException();
            await database.RotateWrappingKeyAsync(CancellationToken.None);
            await database.RotateDataKeyAsync(CancellationToken.None);
            await foreach (var row in database.Current.QuerySql("SELECT * FROM reactivedb_logs()", CancellationToken.None))
            {
                await Assert.That(EncryptedFixture.Leaks(Encoding.UTF8.GetBytes(string.Join('|', row.Values)))).IsFalse();
            }
        }

        var written = Directory.GetFiles(logs);
        await Assert.That(written).IsNotEmpty();
        foreach (var file in written)
        {
            await Assert.That(EncryptedFixture.Leaks(await File.ReadAllBytesAsync(file))).IsFalse();
        }
    }

    /// <summary>Rejects missing arguments of the public surface.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ArgumentsAreRequired()
    {
        using var fixture = new EncryptedFixture();
        var snapshot = new Database().Current;
        await Assert.That(async () => await DatabaseFile.OpenAsync(fixture.Database, new(), (DatabaseFileOptions)null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(async () => await DatabaseBackup.WriteAsync(snapshot, fixture.Database, new(), (IDatabaseKeyProvider)null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(async () => await DatabaseBackup.WriteToStreamAsync(snapshot, Stream.Null, new(), null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(async () => await DatabaseRestore.RestoreAsync(Stream.Null, fixture.Database, new(), (IDatabaseKeyProvider)null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(async () => await DatabaseIntegrity.CheckAsync(fixture.Database, new(), null!, CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(static async () => await Database.FromCheckpointAsync(default, new(), null!, CancellationToken.None)).Throws<ArgumentNullException>();
        var options = new DatabaseFileOptions();
        await using var plain = await DatabaseFile.OpenAsync(fixture.Database, new(), options, CancellationToken.None);
        await Assert.That(async () => await plain.RotateDataKeyAsync(CancellationToken.None)).Throws<InvalidOperationException>();
    }

    /// <summary>Checks that opening fails with a key error and that the error reveals nothing.</summary>
    /// <param name="path">Database path.</param>
    /// <param name="provider">Unsuitable keys.</param>
    /// <returns>Test completion.</returns>
    private static async Task RejectAsync(string path, IDatabaseKeyProvider? provider)
    {
        var error = await Assert.That(async () => await EncryptedFixture.OpenAsync(path, provider)).Throws<DatabaseKeyException>();
        await Assert.That(EncryptedFixture.Leaks(Encoding.UTF8.GetBytes(error!.ToString()))).IsFalse();
        await Assert.That(error.InnerException).IsNull();
    }
}
