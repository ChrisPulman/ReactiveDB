// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Security.Cryptography;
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
    /// <returns>Completion of durable staging and atomic publication.</returns>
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
            var payload = new ArrayBufferWriter<byte>();
            await using (var writer = new Utf8JsonWriter(payload))
            {
                schema.Write(writer, snapshot, cancellationToken);
            }

            var digest = SHA256.HashData(payload.WrittenSpan);
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, BufferSize, FileOptions.Asynchronous | FileOptions.WriteThrough))
            {
                await stream.WriteAsync(digest, cancellationToken).ConfigureAwait(false);
                await stream.WriteAsync(payload.WrittenMemory, cancellationToken).ConfigureAwait(false);
                await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
            }

            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporary, destination);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}
