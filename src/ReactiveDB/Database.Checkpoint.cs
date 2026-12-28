// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;

namespace ReactiveDB;

/// <summary>Restores portable checkpoints to in-memory catalogs.</summary>
public sealed partial class Database
{
    /// <summary>Restores an independent in-memory database from a standalone .dbrx checkpoint without file-system access.</summary>
    /// <param name="checkpoint">Complete checkpoint image. The caller retains ownership.</param>
    /// <param name="schema">Typed table serialization registrations.</param>
    /// <param name="cancellationToken">Cancels validation and recovery.</param>
    /// <returns>A database with the recovered catalog and the normal reactive APIs.</returns>
    /// <exception cref="InvalidDataException">The image is corrupt or incomplete.</exception>
    public static async ValueTask<Database> FromCheckpointAsync(ReadOnlyMemory<byte> checkpoint, DatabaseSchema schema, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(schema);
        cancellationToken.ThrowIfCancellationRequested();
        _ = JournalFiles.ValidateLength(checkpoint.Length);
        var image = checkpoint.ToArray();
        await using var stream = new MemoryStream(image, writable: false);
        var prefix = image.AsSpan(0, sizeof(long));
        System.Text.Json.JsonDocument document;
        var paged = CheckpointPages.IsPaged(prefix);
        if (CheckpointPageFile.IsFormat3(prefix) || (!paged && await CheckpointPageFile.HasSecondarySuperblockAsync(stream, cancellationToken).ConfigureAwait(false)))
        {
            document = await CheckpointPageFile.ReadAsync(stream, null, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            ReadOnlyMemory<byte> payload;
            if (paged)
            {
                payload = await CheckpointPages.ReadAsync(stream, cancellationToken).ConfigureAwait(false);
            }
            else
            {
                const int size = SHA256.HashSizeInBytes;
                payload = image.AsMemory(size);
                var digest = await JournalRecoveryWork.HashAsync(payload, cancellationToken).ConfigureAwait(false);
                if (!digest.AsSpan().SequenceEqual(image.AsSpan(0, size)))
                {
                    throw new InvalidDataException("Incomplete or corrupt ReactiveDB checkpoint.");
                }
            }

            document = await JournalRecoveryWork.ParseAsync(payload, cancellationToken).ConfigureAwait(false);
        }

        using (document)
        {
            var snapshot = schema.Read(document.RootElement, cancellationToken);
            var restored = await SqlRelations.RestoreAsync(snapshot, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            var database = new Database();
            database._current = new(restored.Version, restored.Tables, restored.CommitId, restored.RandomState)
            {
                Relations = restored.Relations,
                Sequences = restored.Sequences,
                Definitions = restored.Definitions,
                Extensions = database._current.Extensions,
            };
            return database;
        }
    }
}
