// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace ReactiveDB;

/// <summary>Publishes consistent, standalone checkpoint backups.</summary>
public static class DatabaseBackup
{
    /// <summary>Output buffer size.</summary>
    private const int BufferSize = 4096;

    /// <summary>Backs up one captured commit to a new checkpoint file.</summary>
    /// <param name="snapshot">Immutable committed catalog to capture.</param>
    /// <param name="path">Destination file; extensionless paths receive .dbrx.</param>
    /// <param name="schema">Serialization registrations for typed tables.</param>
    /// <param name="cancellationToken">Cancels before publication.</param>
    /// <returns>Completion of staging and durable publication.</returns>
    /// <remarks>
    /// A successful return is a durable acknowledgement: the staged backup was flushed to stable storage, published by rename,
    /// and its directory was flushed. An <see cref="IOException"/> after the rename means the backup is visible but its survival
    /// after power loss is indeterminate; the barrier is not retried. See docs/durability.md.
    /// Large snapshots are serialized on the thread pool; registered codecs must not rely on the caller's thread.
    /// </remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ValueTask WriteAsync(DatabaseSnapshot snapshot, string path, DatabaseSchema schema, CancellationToken cancellationToken) =>
        WriteAsync(snapshot, path, schema, StorageBarrier.Platform, cancellationToken);

    /// <summary>Backs up one captured commit to a new encrypted checkpoint file.</summary>
    /// <param name="snapshot">Immutable committed catalog to capture, from an encrypted or unencrypted database.</param>
    /// <param name="path">Destination file; extensionless paths receive .dbrx.</param>
    /// <param name="schema">Serialization registrations for typed tables.</param>
    /// <param name="keyProvider">Source of the wrapping key. Its current key protects the backup.</param>
    /// <param name="cancellationToken">Cancels before publication.</param>
    /// <returns>Completion of staging and durable publication.</returns>
    /// <exception cref="DatabaseKeyException">The provider did not supply its current key.</exception>
    /// <remarks>The backup has its own database identity and random data key. The publication guarantees match an unencrypted backup.</remarks>
    public static ValueTask WriteAsync(DatabaseSnapshot snapshot, string path, DatabaseSchema schema, IDatabaseKeyProvider keyProvider, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(keyProvider);
        return WriteAsync(snapshot, path, schema, StorageBarrier.Platform, cancellationToken, keyProvider);
    }

    /// <summary>Writes a standalone checkpoint to a caller-owned writable stream, leaving it open.</summary>
    /// <param name="snapshot">Immutable committed catalog to capture.</param>
    /// <param name="destination">Writable destination; seeking is not required.</param>
    /// <param name="schema">Serialization registrations for typed tables.</param>
    /// <param name="cancellationToken">Cancels serialization and output; partial output may remain.</param>
    /// <returns>Completion of checkpoint output and flushing.</returns>
    /// <exception cref="ArgumentException">The destination is not writable.</exception>
    /// <exception cref="InvalidOperationException">The snapshot belongs to an encrypted database.</exception>
    /// <remarks>For large snapshots, serialization and stream output do not resume on the caller's context.</remarks>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static ValueTask WriteToStreamAsync(DatabaseSnapshot snapshot, Stream destination, DatabaseSchema schema, CancellationToken cancellationToken) =>
        WriteToStreamCoreAsync(snapshot, destination, schema, null, cancellationToken);

    /// <summary>Writes an encrypted standalone checkpoint to a caller-owned writable stream, leaving it open.</summary>
    /// <param name="snapshot">Immutable committed catalog to capture, from an encrypted or unencrypted database.</param>
    /// <param name="destination">Writable destination; seeking is not required.</param>
    /// <param name="schema">Serialization registrations for typed tables.</param>
    /// <param name="keyProvider">Source of the wrapping key. Its current key protects the backup.</param>
    /// <param name="cancellationToken">Cancels serialization and output; partial output may remain.</param>
    /// <returns>Completion of checkpoint output and flushing.</returns>
    /// <exception cref="ArgumentException">The destination is not writable.</exception>
    /// <exception cref="DatabaseKeyException">The provider did not supply its current key.</exception>
    /// <remarks>The backup has its own database identity and random data key, so it does not depend on the source database.</remarks>
    public static ValueTask WriteToStreamAsync(
        DatabaseSnapshot snapshot,
        Stream destination,
        DatabaseSchema schema,
        IDatabaseKeyProvider keyProvider,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(keyProvider);
        return WriteToStreamCoreAsync(snapshot, destination, schema, keyProvider, cancellationToken);
    }

    /// <summary>Backs up one captured commit to a new checkpoint file through a supplied stable-storage barrier.</summary>
    /// <param name="snapshot">Immutable committed catalog to capture.</param>
    /// <param name="path">Destination file; extensionless paths receive .dbrx.</param>
    /// <param name="schema">Serialization registrations for typed tables.</param>
    /// <param name="barrier">Stable-storage barrier for the staged file and its directory.</param>
    /// <param name="cancellationToken">Cancels before publication.</param>
    /// <param name="keyProvider">Host key source, or null for plaintext.</param>
    /// <returns>Completion of staging and durable publication.</returns>
    /// <exception cref="IOException">The destination or its journal exists, or the output fails.</exception>
    internal static async ValueTask WriteAsync(
        DatabaseSnapshot snapshot,
        string path,
        DatabaseSchema schema,
        StorageBarrier barrier,
        CancellationToken cancellationToken,
        IDatabaseKeyProvider? keyProvider = null)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(schema);
        cancellationToken.ThrowIfCancellationRequested();
        var destination = Path.GetFullPath(Path.HasExtension(path) ? path : path + DatabaseFile.FileExtension);
        if (Path.Exists($"{destination}.wal"))
        {
            throw new IOException("The backup destination already has a journal, which would change or damage the backup.");
        }

        var temporary = $"{destination}.{Guid.NewGuid():N}{LeftoverFiles.Backup}";
        try
        {
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, BufferSize, FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                await WriteToStreamCoreAsync(snapshot, stream, schema, keyProvider, cancellationToken).ConfigureAwait(false);
            }

            cancellationToken.ThrowIfCancellationRequested();
            barrier.Publish(temporary, destination, overwrite: false, cancellationToken);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    /// <summary>Writes a standalone checkpoint in plaintext or encrypted form.</summary>
    /// <param name="snapshot">Immutable committed catalog to capture.</param>
    /// <param name="destination">Writable destination.</param>
    /// <param name="schema">Serialization registrations for typed tables.</param>
    /// <param name="keyProvider">Host key source, or null for plaintext.</param>
    /// <param name="cancellationToken">Cancels serialization and output.</param>
    /// <returns>Completion of checkpoint output and flushing.</returns>
    /// <exception cref="ArgumentException">The destination is not writable.</exception>
    /// <exception cref="InvalidOperationException">A plaintext backup of an encrypted database was requested.</exception>
    private static async ValueTask WriteToStreamCoreAsync(
        DatabaseSnapshot snapshot,
        Stream destination,
        DatabaseSchema schema,
        IDatabaseKeyProvider? keyProvider,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(schema);
        if (!destination.CanWrite)
        {
            throw new ArgumentException("The destination must be writable.", nameof(destination));
        }

        if (keyProvider is null && snapshot.RandomState.Encrypted)
        {
            throw new InvalidOperationException("The snapshot belongs to an encrypted database. Supply a key provider for its backup.");
        }

        using var protection = keyProvider is null ? null : await DatabaseProtection.CreateAsync(keyProvider, cancellationToken).ConfigureAwait(false);
        if (StagingWork.RequiresYield(snapshot, null, cancellationToken))
        {
            await Task.CompletedTask.ConfigureAwait(ConfigureAwaitOptions.ForceYielding);
            cancellationToken.ThrowIfCancellationRequested();
        }

        var payload = new ArrayBufferWriter<byte>();
        await using (var writer = new Utf8JsonWriter(payload))
        {
            schema.Write(writer, snapshot, cancellationToken);
        }

        var digest = await JournalRecoveryWork.HashAsync(payload.WrittenMemory, cancellationToken).ConfigureAwait(false);
        if (protection is not null)
        {
            _ = await protection.WriteAsync(destination, new(ProtectedRole.Checkpoint, [digest, payload.WrittenMemory]), null, cancellationToken).ConfigureAwait(false);
            return;
        }

        await destination.WriteAsync(digest, cancellationToken).ConfigureAwait(false);
        await destination.WriteAsync(payload.WrittenMemory, cancellationToken).ConfigureAwait(false);
        await destination.FlushAsync(cancellationToken).ConfigureAwait(false);
    }
}
