// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.IO.Compression;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Platform;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data;

/// <summary>Maintenance of ReactiveDB databases. Every operation can be canceled and leaves the database usable.</summary>
internal static class NativeMaintenance
{
    /// <summary>Extension of a backup compressed with gzip.</summary>
    internal const string GzipExtension = ".gz";

    /// <summary>Extension of a backup compressed with Zstandard.</summary>
    internal const string ZstandardExtension = ".zst";

    /// <summary>Name of the format column in the storage report.</summary>
    private const string FormatColumn = "format";

    /// <summary>Extension of files that are not complete yet.</summary>
    private const string PartialExtension = ".partial";

#if NET11_0_OR_GREATER
    /// <summary>Gets a value indicating whether backups can use Zstandard, which is smaller and faster than gzip.</summary>
    internal static bool HasZstandard => true;
#else
    /// <summary>Gets a value indicating whether backups can use Zstandard, which is smaller and faster than gzip.</summary>
    internal static bool HasZstandard => false;
#endif

    /// <summary>Reads the layout of the database file.</summary>
    /// <param name="store">Open database.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The layout.</returns>
    internal static async Task<CheckpointFormat> FormatAsync(NativeStore store, CancellationToken cancellationToken)
    {
        var format = CheckpointFormat.Compact;
        await foreach (var row in store.Current.QuerySql($"SELECT {FormatColumn} FROM pragma_metadata_info()", cancellationToken).ConfigureAwait(false))
        {
            format = row[FormatColumn] switch
            {
                "RDBPAGE1" => CheckpointFormat.Paged,
                "RDBRX003" => CheckpointFormat.Incremental,
                _ => CheckpointFormat.Compact,
            };
        }

        return format;
    }

    /// <summary>Merges the change log into the database file without changing the layout of the file.</summary>
    /// <param name="store">Open database.</param>
    /// <param name="progress">Receives the current step, or null.</param>
    /// <param name="cancellationToken">Stops the merge. The database keeps its change log.</param>
    /// <returns>Completion of the merge.</returns>
    internal static async Task CheckpointAsync(NativeStore store, IProgress<string>? progress, CancellationToken cancellationToken) =>
        await ConvertAsync(store, await FormatAsync(store, cancellationToken).ConfigureAwait(false), progress, cancellationToken).ConfigureAwait(false);

    /// <summary>Merges the change log and writes the database file in another layout.</summary>
    /// <param name="store">Open database.</param>
    /// <param name="format">New layout.</param>
    /// <param name="progress">Receives the current step, or null.</param>
    /// <param name="cancellationToken">Stops the change. The database keeps its file and change log.</param>
    /// <returns>Completion of the change.</returns>
    /// <exception cref="InvalidOperationException">The database has no file.</exception>
    internal static async Task ConvertAsync(NativeStore store, CheckpointFormat format, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        if (store.File is not { } file)
        {
            throw new InvalidOperationException("A database in memory has no file or change log. Save it to a file first.");
        }

        progress?.Report("Waiting for running changes");
        _ = await store.Writer.RunAsync(
            async token =>
            {
                progress?.Report("Writing the database file");
                var writing = format switch
                {
                    CheckpointFormat.Paged => file.CheckpointPagedAsync(token),
                    CheckpointFormat.Incremental => file.CheckpointFormat3Async(token),
                    _ => file.CheckpointAsync(token),
                };
                await writing.ConfigureAwait(false);
                return true;
            },
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Saves the current state of a database, in a file or in memory, to one file while the database stays in use.</summary>
    /// <param name="store">Open database.</param>
    /// <param name="path">Backup path. The extensions .gz and .zst compress it.</param>
    /// <param name="progress">Receives the current step, or null.</param>
    /// <param name="cancellationToken">Stops the backup and leaves an earlier file unchanged.</param>
    /// <returns>Completion of the backup.</returns>
    /// <exception cref="IOException">The backup would replace a database that is in use.</exception>
    internal static async Task BackUpAsync(NativeStore store, string path, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        var full = Path.GetFullPath(path);
        if (full.Equals(store.Path, OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase))
        {
            throw new IOException("Choose another file. A backup cannot replace the open database.");
        }

        DatabaseFiles.CheckReplaceable(full);
        var partial = $"{full}.{Guid.NewGuid():N}{PartialExtension}";
        progress?.Report("Writing the backup");
        try
        {
            var snapshot = store.Current;
            var output = AtomicFile.CreateLike(partial, store.Path);
            await using (output.ConfigureAwait(false))
            {
                var target = Compress(output, full);
                await using (target.ConfigureAwait(false))
                {
                    await DatabaseBackup.WriteToStreamAsync(snapshot, target, store.Schema, cancellationToken).ConfigureAwait(false);
                }
            }

            cancellationToken.ThrowIfCancellationRequested();
            AtomicFile.Replace(partial, full);
        }
        finally
        {
            File.Delete(partial);
        }
    }

    /// <summary>Creates a database from a backup. The current state of a backup can be plain or compressed.</summary>
    /// <param name="source">Backup path.</param>
    /// <param name="destination">Path of the new database.</param>
    /// <param name="progress">Receives the current step, or null.</param>
    /// <param name="cancellationToken">Stops the restore and removes the new database.</param>
    /// <returns>Completion of the restore.</returns>
    /// <exception cref="IOException">The destination exists.</exception>
    internal static async Task RestoreAsync(string source, string destination, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        var full = Path.GetFullPath(destination);
        CheckNew(full);
        progress?.Report("Reading the backup and writing the new database");
        try
        {
            _ = await ApplicationTables.RegisterAsync(
                async schema =>
                {
                    var input = TableFiles.OpenShared(source);
                    await using (input.ConfigureAwait(false))
                    {
                        var plain = Decompress(input, source);
                        await using (plain.ConfigureAwait(false))
                        {
                            await DatabaseRestore.RestoreAsync(plain, full, schema, cancellationToken).ConfigureAwait(false);
                        }
                    }

                    return true;
                },
                []).ConfigureAwait(false);
        }
        catch
        {
            DatabaseFiles.DeleteStaleLock(full);
            throw;
        }
    }

    /// <summary>Checks a database that no program has open: every checksum, every change in its log and every row.</summary>
    /// <param name="path">Database path.</param>
    /// <param name="progress">Receives the current step, or null.</param>
    /// <param name="cancellationToken">Stops the check.</param>
    /// <returns>What was read.</returns>
    /// <exception cref="FileNotFoundException">The database does not exist.</exception>
    internal static async Task<VerifyReport> VerifyAsync(string path, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        var full = Path.GetFullPath(path);
        if (!File.Exists(full) && DatabaseFiles.Segments(full).Count == 0)
        {
            throw new FileNotFoundException($"'{full}' does not exist.", full);
        }

        progress?.Report("Reading the database and its change log");
        var (_, report) = await CheckAsync(full, full, null, cancellationToken).ConfigureAwait(false);
        return report;
    }

    /// <summary>Checks an open database through a temporary copy of its files.</summary>
    /// <param name="store">Open database.</param>
    /// <param name="progress">Receives the current step, or null.</param>
    /// <param name="cancellationToken">Stops the check and removes the copy.</param>
    /// <returns>What was read.</returns>
    /// <exception cref="InvalidOperationException">The database has no file.</exception>
    internal static async Task<VerifyReport> VerifyAsync(NativeStore store, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        var path = store.Path ?? throw new InvalidOperationException("A database in memory has no file to check.");
        using var copy = new TemporaryCopy();
        await CopyAsync(store, path, copy.Path, store.Current.Version, progress, cancellationToken).ConfigureAwait(false);
        progress?.Report("Reading the copy");
        var (_, report) = await CheckAsync(copy.Path, path, store.Schema, cancellationToken).ConfigureAwait(false);
        return report;
    }

    /// <summary>Lists the versions that can still be restored, newest first. Merging the change log removes the older ones.</summary>
    /// <param name="path">Database path. The database can be open.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The versions.</returns>
    internal static async Task<IReadOnlyList<DatabaseVersion>> VersionsAsync(string path, CancellationToken cancellationToken)
    {
        var result = new List<DatabaseVersion>();
        var file = new FileInfo(path);
        var start = file.Exists ? await DatabaseFiles.BaseVersionAsync(path, cancellationToken).ConfigureAwait(false) : 0;
        foreach (var (version, segment) in DatabaseFiles.Segments(path))
        {
            if (version > (start ?? 0))
            {
                result.Insert(0, new(version, segment.LastWriteTimeUtc, segment.Length, false));
            }
        }

        if (file.Exists && start is { } known)
        {
            result.Add(new(known, file.LastWriteTimeUtc, file.Length, true));
        }

        return result;
    }

    /// <summary>Writes an earlier version of a database to a new file.</summary>
    /// <param name="store">Open database.</param>
    /// <param name="version">Version from the list.</param>
    /// <param name="destination">Path of the new database.</param>
    /// <param name="progress">Receives the current step, or null.</param>
    /// <param name="cancellationToken">Stops the restore and removes the new database.</param>
    /// <returns>Completion of the restore.</returns>
    /// <exception cref="InvalidOperationException">The database has no file, or the version was merged meanwhile.</exception>
    internal static async Task RestoreVersionAsync(NativeStore store, long version, string destination, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        var path = store.Path ?? throw new InvalidOperationException("A database in memory keeps no earlier versions.");
        var full = Path.GetFullPath(destination);
        CheckNew(full);
        using var copy = new TemporaryCopy();
        await CopyAsync(store, path, copy.Path, version, progress, cancellationToken).ConfigureAwait(false);
        progress?.Report("Reading the earlier version");
        var (snapshot, _) = await CheckAsync(copy.Path, full, store.Schema, cancellationToken).ConfigureAwait(false);
        if (snapshot.Version != version)
        {
            throw new InvalidOperationException($"Version {version:N0} is no longer available, because the change log was merged. The oldest version is now {snapshot.Version:N0}.");
        }

        progress?.Report("Writing the new database");
        await DatabaseBackup.WriteAsync(snapshot, full, store.Schema, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Copies the files of an open database while no writer or checkpoint changes them.</summary>
    /// <param name="store">Open database.</param>
    /// <param name="path">Its path.</param>
    /// <param name="destination">Path of the copy.</param>
    /// <param name="version">Last version to copy.</param>
    /// <param name="progress">Receives the current step, or null.</param>
    /// <param name="cancellationToken">Stops copying.</param>
    /// <returns>Completion of the copy.</returns>
    private static async Task CopyAsync(NativeStore store, string path, string destination, long version, IProgress<string>? progress, CancellationToken cancellationToken)
    {
        progress?.Report("Copying the database files");
        if (store.IsReadOnly)
        {
            await DatabaseFiles.CopyAsync(path, destination, version, cancellationToken).ConfigureAwait(false);
            return;
        }

        using var turn = await store.Writer.EnterAsync(cancellationToken).ConfigureAwait(false);
        await DatabaseFiles.CopyAsync(path, destination, version, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Requires a path that no database uses.</summary>
    /// <param name="path">Full path.</param>
    /// <exception cref="IOException">The path is in use.</exception>
    private static void CheckNew(string path)
    {
        if (File.Exists(path) || Directory.Exists(DatabaseFiles.Log(path)))
        {
            throw new IOException($"'{Path.GetFileName(path)}' already exists. Choose another name for the new database.");
        }
    }

    /// <summary>Checks a closed database and counts its rows.</summary>
    /// <param name="path">Database path.</param>
    /// <param name="shown">Path shown to the user.</param>
    /// <param name="schema">Schema that opened the database, or null to discover it.</param>
    /// <param name="cancellationToken">Stops the check.</param>
    /// <returns>The recovered state and the report.</returns>
    private static async Task<(DatabaseSnapshot Snapshot, VerifyReport Report)> CheckAsync(string path, string shown, DatabaseSchema? schema, CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        var known = schema ?? await SchemaAsync(path, cancellationToken).ConfigureAwait(false);
        var snapshot = await DatabaseIntegrity.CheckAsync(path, known, cancellationToken).ConfigureAwait(false);
        var tables = new List<VerifiedTable>();
        const string sql = "SELECT schema_name, table_name, estimated_size FROM reactivedb_tables() ORDER BY schema_name, table_name";
        await foreach (var row in snapshot.QuerySql(sql, cancellationToken).ConfigureAwait(false))
        {
            if (row["estimated_size"] is long count)
            {
                tables.Add(new((string)row["schema_name"]!, (string)row["table_name"]!, count));
            }
        }

        var (logBytes, segments) = DatabaseFiles.Measure(path);
        var bytes = File.Exists(path) ? new FileInfo(path).Length : 0;
        return (snapshot, new(shown, snapshot.Version, tables, bytes, logBytes, segments, Stopwatch.GetElapsedTime(started)));
    }

    /// <summary>Finds the schema of a closed database, which is empty unless a .NET application created tables in it.</summary>
    /// <param name="path">Database path.</param>
    /// <param name="cancellationToken">Stops the search.</param>
    /// <returns>The schema.</returns>
    private static async Task<DatabaseSchema> SchemaAsync(string path, CancellationToken cancellationToken)
    {
        var (file, schema, _) = await new ApplicationTables(path, null).OpenAsync(cancellationToken).ConfigureAwait(false);
        await file.DisposeAsync().ConfigureAwait(false);
        return schema;
    }

    /// <summary>Compresses a backup according to its extension.</summary>
    /// <param name="output">Backup file.</param>
    /// <param name="path">Backup path.</param>
    /// <returns>The stream to write to.</returns>
    /// <exception cref="NotSupportedException">This build cannot write Zstandard.</exception>
    private static Stream Compress(Stream output, string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        GzipExtension => new GZipStream(output, CompressionLevel.Optimal, true),
#if NET11_0_OR_GREATER
        ZstandardExtension => new ZstandardStream(output, CompressionLevel.Optimal, true),
#else
        ZstandardExtension => throw new NotSupportedException("This build cannot write .zst files. Use .gz instead."),
#endif
        _ => output,
    };

    /// <summary>Decompresses a backup according to its extension.</summary>
    /// <param name="input">Backup file.</param>
    /// <param name="path">Backup path.</param>
    /// <returns>The stream to read from.</returns>
    /// <exception cref="NotSupportedException">This build cannot read Zstandard.</exception>
    private static Stream Decompress(Stream input, string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        GzipExtension => new GZipStream(input, CompressionMode.Decompress, true),
#if NET11_0_OR_GREATER
        ZstandardExtension => new ZstandardStream(input, CompressionMode.Decompress, true),
#else
        ZstandardExtension => throw new NotSupportedException("This build cannot read .zst files. Use a .gz or plain backup."),
#endif
        _ => input,
    };
}
