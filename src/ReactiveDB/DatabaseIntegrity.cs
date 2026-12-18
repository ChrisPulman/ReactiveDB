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
    public static async ValueTask<DatabaseSnapshot> CheckAsync(string path, DatabaseSchema schema, CancellationToken token)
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
        using var document = await JournalFiles.ReadAsync(fullPath, token).ConfigureAwait(false);
        var checkpoint = schema.Read(document.RootElement, token);
        var recovered = await JournalFiles.RecoverAsync(fullPath, schema, checkpoint, token).ConfigureAwait(false);
        var restored = await SqlRelations.RestoreAsync(recovered, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        return restored;
    }
}
