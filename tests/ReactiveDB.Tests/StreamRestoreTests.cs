// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Checks publication and ownership of streamed backups.</summary>
public sealed class StreamRestoreTests
{
    /// <summary>Checks checkpoint length without allocating oversized fixtures.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task BoundedLength()
    {
        await Assert.That(DatabaseRestore.ValidateLength(Array.MaxLength - 1L, 1)).IsEqualTo((long)Array.MaxLength);
        await Assert.That(static () => DatabaseRestore.ValidateLength(Array.MaxLength, 1)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects invalid inputs and cancellation before touching files.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task ValidateInputs()
    {
        const string unused = "unused";
        await using var source = new MemoryStream();
        await Assert.That(static async () => await DatabaseRestore.RestoreAsync(null!, unused, new(), CancellationToken.None)).Throws<ArgumentNullException>();
        await Assert.That(async () => await DatabaseRestore.RestoreAsync(source, " ", new(), CancellationToken.None)).Throws<ArgumentException>();
        await Assert.That(async () => await DatabaseRestore.RestoreAsync(source, unused, null!, CancellationToken.None)).Throws<ArgumentNullException>();
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        await Assert.That(async () => await DatabaseRestore.RestoreAsync(source, unused, new(), cancellation.Token)).Throws<OperationCanceledException>();
        var closed = new MemoryStream();
        await closed.DisposeAsync();
        await Assert.That(async () => await DatabaseRestore.RestoreAsync(closed, unused, new(), CancellationToken.None)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Rejects each conflicting destination sidecar.</summary>
    /// <param name="kind">Conflict representation.</param>
    /// <returns>Test completion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    public async Task Conflicts(int kind)
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var path = Path.Combine(directory.FullName, "restore.dbrx");
            var conflict = kind == 0 ? path : $"{path}.wal";
            if (kind == 1)
            {
                _ = Directory.CreateDirectory(conflict);
            }
            else
            {
                await File.WriteAllTextAsync(conflict, string.Empty);
            }

            await using var source = new MemoryStream();
            await Assert.That(async () => await DatabaseRestore.RestoreAsync(source, path, new(), CancellationToken.None)).Throws<IOException>();
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Removes staging files after invalid checkpoint validation.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task InvalidCheckpoint()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            await using var source = new MemoryStream([1]);
            var path = Path.Combine(directory.FullName, "restore.dbrx");
            await Assert.That(async () => await DatabaseRestore.RestoreAsync(source, path, new(), CancellationToken.None)).Throws<InvalidDataException>();
            await Assert.That(File.Exists(path)).IsFalse();
            await Assert.That(Directory.GetFiles(directory.FullName, "*.tmp")).IsEmpty();
        }
        finally
        {
            directory.Delete(true);
        }
    }

    /// <summary>Restores a backup and rejects overwriting its destination.</summary>
    /// <returns>Test completion.</returns>
    [Test]
    public async Task RestoreBackup()
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var original = Path.Combine(directory.FullName, "original.dbrx");
            var backup = Path.Combine(directory.FullName, "backup.dbrx");
            var destination = Path.Combine(directory.FullName, "restored");
            await using (var database = await DatabaseFile.OpenAsync(original, new(), CancellationToken.None))
            {
                _ = await database.ExecuteSqlAsync("CREATE TABLE items (id INTEGER)", CancellationToken.None);
                await DatabaseBackup.WriteAsync(database.Current, backup, new(), CancellationToken.None);
            }

            await using var source = File.OpenRead(backup);
            await DatabaseRestore.RestoreAsync(source, destination, new(), CancellationToken.None);
            await Assert.That(source.CanRead).IsTrue();
            await using (var restored = await DatabaseFile.OpenAsync(destination, new(), CancellationToken.None))
            {
                await Assert.That(restored.Current.Version).IsEqualTo(1L);
            }

            await Assert.That(async () => await DatabaseRestore.RestoreAsync(source, destination, new(), CancellationToken.None)).Throws<IOException>();
            await Assert.That(Directory.GetFiles(directory.FullName, "*.tmp")).IsEmpty();
        }
        finally
        {
            directory.Delete(true);
        }
    }
}
