// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Tests file ownership and sidecar validation for WAL snapshots.</summary>
public sealed class SqliteWalPathTests
{
    /// <summary>Number of committed rows in the reference WAL.</summary>
    private const int ExpectedRowCount = 2;

    /// <summary>Reads committed rows and releases both files on disposal.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OpenWalAsync_ReadsAdjacentWalAndReleasesFiles() =>
        WithFilesAsync(static async path =>
        {
            await using (var snapshot = await SqliteSnapshot.OpenWalAsync(path, CancellationToken.None))
            {
                var count = 0;
                await foreach (var row in snapshot.ReadTableAsync("readings", CancellationToken.None))
                {
                    count++;
                    await Assert.That(row.RowId).IsEqualTo((long)count);
                    await Assert.That(row.Values[1]).IsEqualTo(count == 1 ? "after" : "second");
                }

                await Assert.That(count).IsEqualTo(ExpectedRowCount);
            }

            await using var database = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            await using var wal = new FileStream($"{path}-wal", FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            await Assert.That(database.CanRead && wal.CanRead).IsTrue();
        });

    /// <summary>Requires the adjacent WAL file.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OpenWalAsync_MissingWal_Throws() =>
        WithFilesAsync(static async path =>
        {
            File.Delete($"{path}-wal");
            await Assert.That(async () => await SqliteSnapshot.OpenWalAsync(path, CancellationToken.None)).Throws<FileNotFoundException>();
        });

    /// <summary>Rejects rollback journals even when a WAL is present.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OpenWalAsync_RollbackJournal_Throws() =>
        WithFilesAsync(static async path =>
        {
            await File.WriteAllBytesAsync($"{path}-journal", [0]);
            await Assert.That(async () => await SqliteSnapshot.OpenWalAsync(path, CancellationToken.None)).Throws<NotSupportedException>();
        });

    /// <summary>Rejects whitespace paths.</summary>
    /// <returns>Completion.</returns>
    [Test]
    public async Task OpenWalAsync_WhitespacePath_Throws() =>
        await Assert.That(static async () => await SqliteSnapshot.OpenWalAsync(" ", CancellationToken.None)).Throws<ArgumentException>();

    /// <summary>Honors cancellation and releases any opened files.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OpenWalAsync_Cancelled_Throws() =>
        WithFilesAsync(static async path =>
        {
            await Assert.That(async () => await SqliteSnapshot.OpenWalAsync(path, new(true))).Throws<OperationCanceledException>();
            await using var database = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            await using var wal = new FileStream($"{path}-wal", FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            await Assert.That(database.CanRead && wal.CanRead).IsTrue();
        });

    /// <summary>Releases both handles when WAL validation fails.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OpenWalAsync_InvalidWal_ReleasesFiles() =>
        WithFilesAsync(static async path =>
        {
            await File.WriteAllBytesAsync($"{path}-wal", [0]);
            await Assert.That(async () => await SqliteSnapshot.OpenWalAsync(path, CancellationToken.None)).Throws<InvalidDataException>();
            await using var database = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            await using var wal = new FileStream($"{path}-wal", FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            await Assert.That(database.CanRead && wal.CanRead).IsTrue();
        });

    /// <summary>The standalone opener continues to reject an adjacent WAL.</summary>
    /// <returns>Completion.</returns>
    [Test]
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public Task OpenAsync_AdjacentWal_Throws() =>
        WithFilesAsync(static async path =>
            await Assert.That(async () => await SqliteSnapshot.OpenAsync(path, CancellationToken.None)).Throws<NotSupportedException>());

    /// <summary>Creates isolated adjacent files for an individual test.</summary>
    /// <param name="action">The test action.</param>
    /// <returns>Completion.</returns>
    private static async Task WithFilesAsync(Func<string, Task> action)
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.sqlite");
        try
        {
            await File.WriteAllBytesAsync(path, SqliteWalFixture.Database());
            await File.WriteAllBytesAsync($"{path}-wal", SqliteWalFixture.Wal());
            await action(path);
        }
        finally
        {
            File.Delete($"{path}-journal");
            File.Delete($"{path}-wal");
            File.Delete(path);
        }
    }
}
