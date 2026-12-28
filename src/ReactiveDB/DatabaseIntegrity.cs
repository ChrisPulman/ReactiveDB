// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Verifies persisted catalogs without publishing changes.</summary>
public static class DatabaseIntegrity
{
    /// <summary>Verifies a checkpoint, replays its published journal, and restores relation indexes.</summary>
    /// <param name="path">Existing checkpoint path.</param>
    /// <param name="schema">Registered recovery codecs.</param>
    /// <param name="token">Cancels verification.</param>
    /// <returns>The verified immutable snapshot, including its recovered version.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static ValueTask<DatabaseSnapshot> CheckAsync(string path, DatabaseSchema schema, CancellationToken token) => CheckCoreAsync(path, schema, null, token);

    /// <summary>Authenticates an encrypted checkpoint and its journal, replays the journal, and restores relation indexes.</summary>
    /// <param name="path">Existing checkpoint path.</param>
    /// <param name="schema">Registered recovery codecs.</param>
    /// <param name="keyProvider">Source of the wrapping key named in the checkpoint.</param>
    /// <param name="token">Cancels verification.</param>
    /// <returns>The verified immutable snapshot, including its recovered version.</returns>
    /// <exception cref="DatabaseKeyException">The database is not encrypted, or its key is missing or incorrect.</exception>
    /// <exception cref="InvalidDataException">A file is damaged or modified.</exception>
    public static ValueTask<DatabaseSnapshot> CheckAsync(string path, DatabaseSchema schema, IDatabaseKeyProvider keyProvider, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(keyProvider);
        return CheckCoreAsync(path, schema, keyProvider, token);
    }

    /// <summary>Verifies a plaintext or encrypted database.</summary>
    /// <param name="path">Existing checkpoint path.</param>
    /// <param name="schema">Registered recovery codecs.</param>
    /// <param name="keyProvider">Host key source, or null for plaintext.</param>
    /// <param name="token">Cancels verification.</param>
    /// <returns>The verified snapshot.</returns>
    private static async ValueTask<DatabaseSnapshot> CheckCoreAsync(string path, DatabaseSchema schema, IDatabaseKeyProvider? keyProvider, CancellationToken token)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(schema);
        token.ThrowIfCancellationRequested();
        var fullPath = Path.GetFullPath(path);
        if (!Path.HasExtension(fullPath) && !File.Exists(fullPath) && !Directory.Exists($"{fullPath}.wal"))
        {
            fullPath += DatabaseFile.FileExtension;
        }

        using var lease = File.OpenHandle($"{fullPath}.lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        DatabaseProtection? protection = null;
        System.Text.Json.JsonDocument document;
        if (keyProvider is null)
        {
            document = await JournalFiles.ReadAsync(fullPath, token).ConfigureAwait(false);
        }
        else
        {
            (document, protection) = await DatabaseProtection.ReadAsync(fullPath, keyProvider, token).ConfigureAwait(false);
        }

        using var ownedDocument = document;
        using var ownedProtection = protection;
        var checkpoint = schema.Read(document.RootElement, token);
        var recovered = await JournalFiles.RecoverAsync(fullPath, schema, checkpoint, protection, token).ConfigureAwait(false);
        var restored = await SqlRelations.RestoreAsync(recovered, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (protection is not null)
        {
            restored.RandomState.MarkEncrypted();
        }

        return restored;
    }
}
