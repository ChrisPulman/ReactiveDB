// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data;

/// <summary>Maintenance for ReactiveDB database files.</summary>
internal static class NativeMaintenance
{
    /// <summary>Folds the write-ahead log into the database file.</summary>
    /// <param name="file">Open database.</param>
    /// <param name="cancellationToken">Stops the checkpoint.</param>
    /// <returns>Completion of the checkpoint.</returns>
    internal static async Task CheckpointAsync(DatabaseFile file, CancellationToken cancellationToken) =>
        await file.CheckpointAsync(cancellationToken).ConfigureAwait(false);

    /// <summary>Writes the current snapshot to a new file while the database stays in use.</summary>
    /// <param name="session">Open database.</param>
    /// <param name="path">Backup path.</param>
    /// <param name="cancellationToken">Stops the backup.</param>
    /// <returns>Completion of the backup.</returns>
    /// <exception cref="IOException">The backup would replace the open database.</exception>
    internal static async Task BackUpAsync(NativeSession session, string path, CancellationToken cancellationToken)
    {
        if (Path.GetFullPath(path) == session.Location)
        {
            throw new IOException("Choose another file. A backup cannot replace the open database.");
        }

        await DatabaseBackup.WriteAsync(session.File!.Current, path, new(), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Verifies a closed database and its change log.</summary>
    /// <param name="path">Database path.</param>
    /// <param name="cancellationToken">Stops the check.</param>
    /// <returns>Completion of the check.</returns>
    internal static async Task VerifyAsync(string path, CancellationToken cancellationToken) =>
        _ = await DatabaseIntegrity.CheckAsync(path, new(), cancellationToken).ConfigureAwait(false);
}
