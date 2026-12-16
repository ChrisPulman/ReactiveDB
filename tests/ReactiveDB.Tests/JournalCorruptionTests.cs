// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks recovery rejects damaged or inconsistent journals.</summary>
public sealed class JournalCorruptionTests
{
    /// <summary>Test value for SecondKey.</summary>
    private const int SecondKey = 2;

    /// <summary>Test value for ThirdKey.</summary>
    private const int ThirdKey = 3;

    /// <summary>The table persisted by the tests.</summary>
    private static readonly TableDefinition<int, int> Items = new TableDefinition<int, int>("items", static row => row).WithColumn("id", static row => row);

    /// <summary>Rejects a journal segment whose payload no longer matches its checksum.</summary>
    /// <returns>The test task.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task CorruptPayloadIsRejected() =>
        WithPathAsync(static async path =>
        {
            var versions = await CreateJournalAsync(path);
            var segment = SegmentPath(path, versions.Second);
            var bytes = await File.ReadAllBytesAsync(segment);
            bytes[^1] ^= 1;
            await File.WriteAllBytesAsync(segment, bytes);
            await AssertRejectedAsync(path);
        });

    /// <summary>Rejects a checksummed segment from a different history at the expected version.</summary>
    /// <returns>The test task.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ForeignCommitIsRejected() =>
        WithPathAsync(static async path =>
        {
            var other = $"{path}.other";
            var versions = await CreateJournalAsync(path);
            _ = await CreateJournalAsync(other);
            File.Copy(SegmentPath(other, versions.Third), SegmentPath(path, versions.Third), overwrite: true);
            await AssertRejectedAsync(path);
        });

    /// <summary>Rejects a gap between the checkpoint and a later journal segment.</summary>
    /// <returns>The test task.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task MissingIntermediateSegmentIsRejected() =>
        WithPathAsync(static async path =>
        {
            var versions = await CreateJournalAsync(path);
            File.Delete(SegmentPath(path, versions.Second));
            await AssertRejectedAsync(path);
        });

    /// <summary>Rejects journal segments when their checkpoint is missing.</summary>
    /// <returns>The test task.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task MissingCheckpointIsRejected() =>
        WithPathAsync(static async path =>
        {
            _ = await CreateJournalAsync(path);
            File.Delete(path);
            await AssertRejectedAsync(path);
        });

    /// <summary>Rejects a valid segment whose filename disagrees with its encoded version.</summary>
    /// <returns>The test task.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task SegmentWithMismatchedFilenameIsRejected() =>
        WithPathAsync(static async path =>
        {
            var versions = await CreateJournalAsync(path);
            File.Delete(SegmentPath(path, versions.Second));
            File.Move(SegmentPath(path, versions.Third), SegmentPath(path, versions.Second));
            await AssertRejectedAsync(path);
        });

    /// <summary>Ignores incomplete temporary files while replaying committed segments.</summary>
    /// <returns>The test task.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TemporaryFilesAreIgnored() =>
        WithPathAsync(static async path =>
        {
            var versions = await CreateJournalAsync(path);
            await File.WriteAllBytesAsync($"{SegmentPath(path, versions.Third + 1)}.tmp", [0, 1, SecondKey]);
            await using var restored = await DatabaseFile.OpenAsync(path, CreateSchema(), CancellationToken.None);
            await Assert.That(restored.Current.Version).IsEqualTo(versions.Third);
            await Assert.That(restored.Current.Open(Items).Current.Rows.Count).IsEqualTo(ThirdKey);
            await Assert.That(restored.Current.Open(Items).Current.Rows[ThirdKey]).IsEqualTo(ThirdKey);
        });

    /// <summary>Rejects malformed numeric identifiers without pruning files.</summary>
    /// <param name="name">Unrecognized commit filename.</param>
    /// <returns>The test task.</returns>
    [Test]
    [Arguments("short.wal")]
    [Arguments("abcdefghijklmnopqrst.wal")]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task InvalidSegmentName(string name) =>
        WithPathAsync(async path =>
        {
            _ = await CreateJournalAsync(path);
            var file = Path.Combine($"{path}.wal", name);
            await File.WriteAllBytesAsync(file, [0]);
            await AssertRejectedAsync(path);
            await Assert.That(File.Exists(file)).IsTrue();
        });

    /// <summary>Rejects truncation in both checksum and payload without deleting evidence.</summary>
    /// <param name="length">Retained byte count, or negative for a truncated payload.</param>
    /// <returns>Verification completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(31)]
    [Arguments(32)]
    [Arguments(-1)]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task TruncatedPublishedSegment(int length) =>
        WithPathAsync(async path =>
        {
            var versions = await CreateJournalAsync(path);
            var segment = SegmentPath(path, versions.Second);
            var original = await File.ReadAllBytesAsync(segment);
            var retained = length < 0 ? original.Length - 1 : length;
            await File.WriteAllBytesAsync(segment, original.AsMemory(0, retained));
            await AssertRejectedAsync(path);
            await Assert.That(new FileInfo(segment).Length).IsEqualTo((long)retained);
            await File.WriteAllBytesAsync(segment, original);
            await using var recovered = await DatabaseFile.OpenAsync(path, CreateSchema(), CancellationToken.None);
            await Assert.That(recovered.Current.Version).IsEqualTo(versions.Third);
            await Assert.That(recovered.Current.Open(Items).Current.Rows.Count).IsEqualTo(ThirdKey);
        });

    /// <summary>Recovers the published history while an incomplete checkpoint staging file remains.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task InterruptedCheckpointStaging() =>
        WithPathAsync(static async path =>
        {
            var versions = await CreateJournalAsync(path);
            var temporary = $"{path}.{Guid.NewGuid():N}.tmp";
            await File.WriteAllBytesAsync(temporary, [0]);
            await using var recovered = await DatabaseFile.OpenAsync(path, CreateSchema(), CancellationToken.None);
            await Assert.That(recovered.Current.Version).IsEqualTo(versions.Third);
            await Assert.That(recovered.Current.Open(Items).Current.Rows.Count).IsEqualTo(ThirdKey);
            await recovered.CheckpointAsync(CancellationToken.None);
            await Assert.That(File.Exists(temporary)).IsTrue();
        });

    /// <summary>Preserves committed state when publication encounters an obstructing directory.</summary>
    /// <returns>Verification completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task ObstructedJournalPublication() =>
        WithPathAsync(static async path =>
        {
            var versions = await CreateJournalAsync(path);
            await using var database = await DatabaseFile.OpenAsync(path, CreateSchema(), CancellationToken.None);
            var obstruction = SegmentPath(path, versions.Third + 1);
            _ = Directory.CreateDirectory(obstruction);
            await Assert.That(async () => await database.WriteAsync(
                static async (transaction, token) => { _ = await transaction.Open(Items).InsertAsync([0], token); },
                CancellationToken.None)).Throws<IOException>();
            await Assert.That(database.Current.Version).IsEqualTo(versions.Third);
            await Assert.That(database.Current.Open(Items).Current.Rows.ContainsKey(0)).IsFalse();
            Directory.Delete(obstruction);
            _ = await database.WriteAsync(
                static async (transaction, token) => { _ = await transaction.Open(Items).InsertAsync([0], token); },
                CancellationToken.None);
            await Assert.That(database.Current.Version).IsEqualTo(versions.Third + 1);
            await Assert.That(database.Current.Open(Items).Current.Rows.ContainsKey(0)).IsTrue();
        });

    /// <summary>Creates a checkpoint and two committed journal segments.</summary>
    /// <param name="path">The database path.</param>
    /// <returns>The versions of the two journal segments.</returns>
    private static async Task<(long Second, long Third)> CreateJournalAsync(string path)
    {
        await using var database = await DatabaseFile.OpenAsync(path, CreateSchema(), CancellationToken.None);
        _ = await database.WriteAsync(
            static async (transaction, token) =>
            {
                _ = await transaction.Create(Items).InsertAsync([1], token);
            },
            CancellationToken.None);
        _ = await database.WriteAsync(
            static async (transaction, token) =>
            {
                _ = await transaction.Open(Items).InsertAsync([SecondKey], token);
            },
            CancellationToken.None);
        var second = database.Current.Version;
        _ = await database.WriteAsync(
            static async (transaction, token) =>
            {
                _ = await transaction.Open(Items).InsertAsync([ThirdKey], token);
            },
            CancellationToken.None);
        return (second, database.Current.Version);
    }

    /// <summary>Checks opening the journal fails with invalid data.</summary>
    /// <param name="path">The database path.</param>
    /// <returns>The assertion task.</returns>
    private static async Task AssertRejectedAsync(string path) =>
        await Assert.That(async () =>
        {
            await using var rejected = await DatabaseFile.OpenAsync(path, CreateSchema(), CancellationToken.None);
        }).Throws<InvalidDataException>();

    /// <summary>Builds the segment path for a database version.</summary>
    /// <param name="path">The database path.</param>
    /// <param name="version">The committed version.</param>
    /// <returns>The segment path.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string SegmentPath(string path, long version) => Path.Combine($"{path}.wal", $"{version:D20}.wal");

    /// <summary>Creates the test schema.</summary>
    /// <returns>The schema.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static DatabaseSchema CreateSchema() => new DatabaseSchema().Register(Items, StorageJsonContext.Default.Int32Array);

    /// <summary>Runs a test with an isolated database path.</summary>
    /// <param name="action">The test action.</param>
    /// <returns>The test task.</returns>
    private static async Task WithPathAsync(Func<string, Task> action)
    {
        var directory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        _ = Directory.CreateDirectory(directory);
        try
        {
            await action(Path.Combine(directory, "database.dbrx"));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
