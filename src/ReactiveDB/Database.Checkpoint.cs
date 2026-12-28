// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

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
        var document = await CheckpointImage.ReadAsync(checkpoint.ToArray(), null, cancellationToken).ConfigureAwait(false);
        return await RestoreAsync(document, schema, false, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Restores an independent in-memory database from an encrypted checkpoint or backup without file-system access.</summary>
    /// <param name="checkpoint">Complete encrypted image. The caller retains ownership.</param>
    /// <param name="schema">Typed table serialization registrations.</param>
    /// <param name="keyProvider">Source of the wrapping key named in the image.</param>
    /// <param name="cancellationToken">Cancels validation and recovery.</param>
    /// <returns>A database with the recovered catalog and the normal reactive APIs.</returns>
    /// <exception cref="InvalidDataException">The image is corrupt, modified or incomplete.</exception>
    /// <exception cref="DatabaseKeyException">The image is not encrypted, or its key is missing or incorrect.</exception>
    public static async ValueTask<Database> FromCheckpointAsync(ReadOnlyMemory<byte> checkpoint, DatabaseSchema schema, IDatabaseKeyProvider keyProvider, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(keyProvider);
        cancellationToken.ThrowIfCancellationRequested();
        await using var stream = new MemoryStream(checkpoint.ToArray(), writable: false);
        var (document, protection) = await DatabaseProtection.ReadAsync(stream, keyProvider, cancellationToken).ConfigureAwait(false);
        protection.Dispose();
        return await RestoreAsync(document, schema, true, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Rebuilds the catalog from a verified document.</summary>
    /// <param name="document">Verified checkpoint, disposed here.</param>
    /// <param name="schema">Typed table serialization registrations.</param>
    /// <param name="encrypted">Whether the source was encrypted.</param>
    /// <param name="cancellationToken">Cancels recovery.</param>
    /// <returns>The restored database.</returns>
    private static async ValueTask<Database> RestoreAsync(System.Text.Json.JsonDocument document, DatabaseSchema schema, bool encrypted, CancellationToken cancellationToken)
    {
        using (document)
        {
            var snapshot = schema.Read(document.RootElement, cancellationToken);
            var restored = await SqlRelations.RestoreAsync(snapshot, cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            if (encrypted)
            {
                restored.RandomState.MarkEncrypted();
            }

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
