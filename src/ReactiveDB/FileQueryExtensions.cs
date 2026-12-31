// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Enables SQL scans over explicitly granted local files and remote objects.</summary>
public static class FileQueryExtensions
{
    /// <summary>File query entry point.</summary>
    /// <param name="database">Source database with a configured file transfer root.</param>
    extension(Database database)
    {
        /// <summary>Queries local files with a captured catalog snapshot and default limits.</summary>
        /// <param name="sql">SQL containing a file reader or glob table function.</param>
        /// <param name="cancellationToken">Discovery and scan cancellation.</param>
        /// <returns>Rows streamed from files rediscovered on each enumeration.</returns>
        public IAsyncEnumerable<Row> QueryFilesSqlAsync(string sql, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(database);
            return Query(database.Current, sql, database.FileTransferRoot, FileQueryOptions.Default, cancellationToken, database.RemoteFiles);
        }

        /// <summary>Queries local files with explicit whole-file limits.</summary>
        /// <param name="sql">SQL containing a file reader or glob table function.</param>
        /// <param name="options">Limits for whole-file readers.</param>
        /// <param name="cancellationToken">Discovery and scan cancellation.</param>
        /// <returns>Rows streamed from files rediscovered on each enumeration.</returns>
        /// <exception cref="ArgumentNullException">The database or options is null.</exception>
        public IAsyncEnumerable<Row> QueryFilesSqlAsync(string sql, FileQueryOptions options, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(database);
            ArgumentNullException.ThrowIfNull(options);
            return Query(database.Current, sql, database.FileTransferRoot, options, cancellationToken, database.RemoteFiles);
        }
    }

    /// <summary>File query entry point.</summary>
    /// <param name="database">Source database with a configured file transfer root.</param>
    extension(DatabaseFile database)
    {
        /// <summary>Queries local files with a captured catalog snapshot and default limits.</summary>
        /// <param name="sql">SQL containing a file reader or glob table function.</param>
        /// <param name="cancellationToken">Discovery and scan cancellation.</param>
        /// <returns>Rows streamed from files rediscovered on each enumeration.</returns>
        public IAsyncEnumerable<Row> QueryFilesSqlAsync(string sql, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(database);
            return Query(database.Current, sql, database.FileTransferRoot, FileQueryOptions.Default, cancellationToken, database.RemoteFiles);
        }

        /// <summary>Queries local files with explicit whole-file limits.</summary>
        /// <param name="sql">SQL containing a file reader or glob table function.</param>
        /// <param name="options">Limits for whole-file readers.</param>
        /// <param name="cancellationToken">Discovery and scan cancellation.</param>
        /// <returns>Rows streamed from files rediscovered on each enumeration.</returns>
        /// <exception cref="ArgumentNullException">The database or options is null.</exception>
        public IAsyncEnumerable<Row> QueryFilesSqlAsync(string sql, FileQueryOptions options, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(database);
            ArgumentNullException.ThrowIfNull(options);
            return Query(database.Current, sql, database.FileTransferRoot, options, cancellationToken, database.RemoteFiles);
        }
    }

    /// <summary>File query entry point.</summary>
    /// <param name="database">Source snapshot.</param>
    extension(DatabaseSnapshot database)
    {
        /// <summary>Copies the session's retained file rejects in arrival order, with masked excerpts.</summary>
        /// <returns>Independent positions for the records in reactivedb_rejects().</returns>
        public IReadOnlyList<FileDiagnostic> GetFileDiagnostics()
        {
            ArgumentNullException.ThrowIfNull(database);
            return database.Session.Rejects.Diagnostics();
        }

        /// <summary>Queries local files with a captured catalog snapshot and default limits.</summary>
        /// <param name="sql">SQL containing a file reader or glob table function.</param>
        /// <param name="root">Existing trusted local directory granted by the application.</param>
        /// <param name="cancellationToken">Discovery and scan cancellation.</param>
        /// <returns>Rows streamed from files rediscovered on each enumeration.</returns>
        public IAsyncEnumerable<Row> QueryFilesSqlAsync(string sql, string root, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(database);
            return Query(database, sql, root, FileQueryOptions.Default, cancellationToken);
        }

        /// <summary>Queries local files with explicit whole-file limits.</summary>
        /// <param name="sql">SQL containing a file reader or glob table function.</param>
        /// <param name="root">Existing trusted local directory granted by the application.</param>
        /// <param name="options">Limits for whole-file readers.</param>
        /// <param name="cancellationToken">Discovery and scan cancellation.</param>
        /// <returns>Rows streamed from files rediscovered on each enumeration.</returns>
        /// <exception cref="ArgumentNullException">The database, root or options is null.</exception>
        public IAsyncEnumerable<Row> QueryFilesSqlAsync(string sql, string root, FileQueryOptions options, CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(database);
            ArgumentNullException.ThrowIfNull(root);
            ArgumentNullException.ThrowIfNull(options);
            return Query(database, sql, root, options, cancellationToken);
        }
    }

    /// <summary>Captures the grant before returning the deferred query.</summary>
    /// <param name="snapshot">Bound catalog.</param>
    /// <param name="sql">Query text.</param>
    /// <param name="root">Granted local directory.</param>
    /// <param name="options">Whole-file limits.</param>
    /// <param name="token">Query cancellation.</param>
    /// <param name="remote">Optional database-level remote access grant.</param>
    /// <returns>Replayable result.</returns>
    /// <exception cref="UnauthorizedAccessException">No grant is configured.</exception>
    private static IAsyncEnumerable<Row> Query(DatabaseSnapshot snapshot, string sql, string? root, FileQueryOptions options, CancellationToken token, ISqlRemoteFileAccess? remote = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sql);
        var files = SqlFileAccess.Grant(string.IsNullOrWhiteSpace(root) ? null : root);
        remote = options.RemoteFiles ?? remote;
        if (files is null && remote is null)
        {
            throw new UnauthorizedAccessException("File queries require a file transfer root.");
        }

        return MemoryFlowRows.Wrap(Execute(snapshot, sql, files, options, remote, token), snapshot.RandomState.MemoryBudget);
    }

    /// <summary>Discovers the statement's file sources without registering them in the catalog.</summary>
    /// <param name="snapshot">Bound catalog.</param>
    /// <param name="sql">Query text.</param>
    /// <param name="files">Captured local grant, when configured.</param>
    /// <param name="options">Whole-file limits.</param>
    /// <param name="remote">Captured remote access grant.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Projected rows.</returns>
    /// <exception cref="FormatException">No file reader appears in the query.</exception>
    private static async IAsyncEnumerable<Row> Execute(
        DatabaseSnapshot snapshot,
        string sql,
        SqlFileAccess? files,
        FileQueryOptions options,
        ISqlRemoteFileAccess? remote,
        [EnumeratorCancellation] CancellationToken token)
    {
        static SqlPartitionFilter? Filter(string function, SqlFileOptions settings, DatabaseSnapshot source, string query, string alias) =>
            settings.HivePartitioning || function is "read_text" or "read_blob" || (settings.Filename is not null && function is not ("read_parquet" or "parquet_scan"))
                ? SqlPartitionFilter.Create(source.BindNames(query), alias)
                : null;

        token.ThrowIfCancellationRequested();
        var reserved = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var key in snapshot.Tables.Keys)
        {
            _ = reserved.Add(SqlSchemaNames.Split(key).Name);
        }

        var (statement, calls) = SqlFileCalls.Bind(sql, reserved);
        if (calls.Count == 0)
        {
            throw new FormatException("A file query requires a file table function.");
        }

        SqlRejectQuery? rejects = null;
        var sources = new Dictionary<string, ISqlSource>(calls.Count, StringComparer.OrdinalIgnoreCase);
        foreach (var (name, call) in calls)
        {
            var predicate = calls.Count == 1 && call.Function is "read_parquet" or "parquet_scan"
                ? SqlFilePredicate.Normalize(statement, name)
                : string.Empty;
            var partitions = Filter(call.Function, call.Options, snapshot, statement, name);
            var stored = call.Options.StoreRejects ? rejects ??= snapshot.Session.Rejects.BeginQuery() : null;
            var scan = new SqlFileScan(files, call.Function, call.Options, options, predicate, partitions, remote)
            {
                Rejects = stored,
                Encryption = snapshot.Session.ParquetReadEncryption(call.Options.EncryptionConfig),
            };
            sources.Add(name, await scan.BindAsync(token).ConfigureAwait(false));
        }

        await using var cursor = snapshot.QueryFileSources(statement, sources, token).GetAsyncEnumerator(token);
        while (await cursor.MoveNextAsync().ConfigureAwait(false))
        {
            yield return cursor.Current;
        }
    }
}
