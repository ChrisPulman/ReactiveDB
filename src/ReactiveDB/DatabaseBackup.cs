// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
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
    /// <returns>Completion of staging and publication.</returns>
    /// <remarks>
    /// Publication does not guarantee that the backup survives machine or power loss.
    /// Large snapshots are serialized on the thread pool; registered codecs must not rely on the caller's thread.
    /// </remarks>
    public static async ValueTask WriteAsync(DatabaseSnapshot snapshot, string path, DatabaseSchema schema, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(schema);
        cancellationToken.ThrowIfCancellationRequested();
        var destination = Path.GetFullPath(Path.HasExtension(path) ? path : path + DatabaseFile.FileExtension);
        var temporary = $"{destination}.{Guid.NewGuid():N}.tmp";
        try
        {
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, BufferSize, FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                await WriteToStreamAsync(snapshot, stream, schema, cancellationToken).ConfigureAwait(false);
            }

            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporary, destination);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    /// <summary>Writes a standalone checkpoint to a caller-owned writable stream, leaving it open.</summary>
    /// <param name="snapshot">Immutable committed catalog to capture.</param>
    /// <param name="destination">Writable destination; seeking is not required.</param>
    /// <param name="schema">Serialization registrations for typed tables.</param>
    /// <param name="cancellationToken">Cancels serialization and output; partial output may remain.</param>
    /// <returns>Completion of checkpoint output and flushing.</returns>
    /// <exception cref="ArgumentException">The destination is not writable.</exception>
    /// <remarks>For large snapshots, serialization and stream output do not resume on the caller's context.</remarks>
    public static async ValueTask WriteToStreamAsync(DatabaseSnapshot snapshot, Stream destination, DatabaseSchema schema, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(schema);
        if (!destination.CanWrite)
        {
            throw new ArgumentException("The destination must be writable.", nameof(destination));
        }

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
        await destination.WriteAsync(digest, cancellationToken).ConfigureAwait(false);
        await destination.WriteAsync(payload.WrittenMemory, cancellationToken).ConfigureAwait(false);
        await destination.FlushAsync(cancellationToken).ConfigureAwait(false);
    }
}
