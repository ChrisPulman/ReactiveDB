// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data;

/// <summary>The operations shared by persistent and in-memory ReactiveDB databases.</summary>
/// <param name="Connection">Connection holding attachments and the current schema.</param>
/// <param name="Batch">Runs an atomic script.</param>
/// <param name="Files">Queries local files together with stored tables.</param>
/// <param name="Write">Runs one transaction.</param>
/// <param name="Watch">Streams committed snapshots.</param>
/// <param name="File">The open file, or null for an in-memory database.</param>
internal sealed record NativeStore(
    DatabaseConnection Connection,
    Func<string, CancellationToken, ValueTask<long>> Batch,
    Func<string, CancellationToken, IAsyncEnumerable<IReadOnlyDictionary<string, object?>>> Files,
    Func<Func<DatabaseTransaction, CancellationToken, ValueTask>, CancellationToken, ValueTask<long>> Write,
    Func<CancellationToken, IAsyncEnumerable<DatabaseSnapshot>> Watch,
    DatabaseFile? File)
{
    /// <summary>Opens a database file, optionally writing its first checkpoint so that a new file exists at once.</summary>
    /// <param name="path">Database path.</param>
    /// <param name="create">Whether the file must be new.</param>
    /// <param name="cancellationToken">Stops recovery.</param>
    /// <returns>The open store.</returns>
    /// <exception cref="IOException">A new database would replace an existing file.</exception>
    /// <exception cref="FileNotFoundException">The database does not exist.</exception>
    internal static async Task<NativeStore> OpenAsync(string path, bool create, CancellationToken cancellationToken)
    {
        var full = Path.GetFullPath(path);
        var exists = System.IO.File.Exists(full) || Directory.Exists($"{full}.wal");
        if (create && exists)
        {
            throw new IOException($"'{Path.GetFileName(full)}' already exists. Open it instead, or choose another name.");
        }

        if (!create && !exists)
        {
            throw new FileNotFoundException($"'{full}' does not exist.", full);
        }

        var schema = new DatabaseSchema();
        var file = await DatabaseFile.OpenAsync(full, schema, cancellationToken).ConfigureAwait(false);
        try
        {
            if (create)
            {
                _ = await file.WriteAsync(static (_, _) => ValueTask.CompletedTask, cancellationToken).ConfigureAwait(false);
            }

            var root = Root(full);
            file.FileTransferRoot = root;
            var connection = new DatabaseConnection(file, root);
            return new(connection, file.ExecuteBatchAsync, file.QueryFilesSqlAsync, file.WriteAsync, file.WatchAsync, file);
        }
        catch
        {
            await file.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Creates an empty in-memory database.</summary>
    /// <param name="root">Directory available to file queries, or null.</param>
    /// <returns>The open store.</returns>
    internal static NativeStore CreateMemory(string? root)
    {
        var database = new Database { FileTransferRoot = root };
        var connection = new DatabaseConnection(database, root);
        return new(connection, database.ExecuteBatchAsync, database.QueryFilesSqlAsync, database.WriteAsync, database.WatchAsync, null);
    }

    /// <summary>Selects the directory that SQL file functions can use beside a database.</summary>
    /// <param name="path">Full file path.</param>
    /// <returns>The containing directory, or null when it is a drive root.</returns>
    internal static string? Root(string path)
    {
        var directory = Path.GetDirectoryName(path);
        return directory is null || Path.GetPathRoot(directory) == directory ? null : directory;
    }
}
