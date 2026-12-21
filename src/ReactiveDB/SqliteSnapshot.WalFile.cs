// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Opens a copied SQLite database and its adjacent log.</summary>
public sealed partial class SqliteSnapshot
{
    /// <summary>Opens an immutable database copy and its adjacent WAL file.</summary>
    /// <param name="path">Path to the database copy.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The snapshot reader owning both files.</returns>
    /// <exception cref="ArgumentException">The path is empty or whitespace.</exception>
    /// <exception cref="FileNotFoundException">The database or adjacent WAL file does not exist.</exception>
    /// <exception cref="NotSupportedException">An adjacent rollback journal exists.</exception>
    /// <remarks>The files must be a consistent, immutable copy for the lifetime of the reader. Read sharing does not provide SQLite locking or coordinate with a live database.</remarks>
    public static async ValueTask<SqliteSnapshot> OpenWalAsync(string path, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        cancellationToken.ThrowIfCancellationRequested();
        path = Path.GetFullPath(path);
        RejectRollbackJournal(path);
        var database = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, DefaultBufferSize, FileOptions.Asynchronous | FileOptions.RandomAccess);
        try
        {
            var wal = new FileStream($"{path}-wal", FileMode.Open, FileAccess.Read, FileShare.Read, DefaultBufferSize, FileOptions.Asynchronous | FileOptions.RandomAccess);
            try
            {
                RejectRollbackJournal(path);
                return await OpenWalAsync(database, wal, false, cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                CloseFailedOpen(wal);
                throw;
            }
        }
        catch
        {
            CloseFailedOpen(database);
            throw;
        }
    }

    /// <summary>Rejects an adjacent rollback journal.</summary>
    /// <param name="path">Database path.</param>
    /// <exception cref="NotSupportedException">A rollback journal exists.</exception>
    private static void RejectRollbackJournal(string path)
    {
        if (File.Exists($"{path}-journal"))
        {
            throw new NotSupportedException("SQLite rollback journals require recovery before snapshot export.");
        }
    }
}
