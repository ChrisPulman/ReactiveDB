// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Stages a complete COPY directory before a single publication rename.</summary>
internal static partial class SqlTransferFiles
{
    /// <summary>Writes an independent batch, optionally grouped by Hive keys.</summary>
    /// <param name="source">Bound query.</param>
    /// <param name="files">Host grant.</param>
    /// <param name="path">Destination directory.</param>
    /// <param name="options">Transfer settings.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <param name="move">Optional publication rename implementation.</param>
    /// <param name="returned">Receives published file paths and their row counts, if requested.</param>
    /// <returns>Rows exported.</returns>
    internal static async ValueTask<long> WriteDirectoryAsync(
        SqlResult source,
        SqlFileAccess files,
        string path,
        SqlTransferOptions options,
        CancellationToken token,
        Action<string, string, CancellationToken>? move = null,
        List<(string Path, long Count)>? returned = null)
    {
        var destination = files.ResolveLocal(Path.TrimEndingDirectorySeparator(path));
        var exists = ValidateDirectory(destination, options);
        if (source.Rows is SqlDeferred pending)
        {
            source = await pending.ResolveAsync(token).ConfigureAwait(false);
        }

        var batch = Guid.NewGuid().ToString("N");
        var staging = files.ResolveLocal(Path.Combine(Path.GetDirectoryName(destination)!, $".{batch}.tmp"));
        var name = FileName(destination, options);
        _ = Directory.CreateDirectory(staging);
        Exception? failure = null;
        try
        {
            List<(string Path, long Count)>? stagedFiles = returned is null ? null : [];
            var count = options.PartitionBy.Length == 0
                ? await WriteAsync(source, Path.Combine(staging, name), options, token).ConfigureAwait(false)
                : await WriteGroupsAsync(source, staging, name, options, stagedFiles, token).ConfigureAwait(false);
            if (options.PartitionBy.Length == 0)
            {
                stagedFiles?.Add((name, count));
            }

            var target = exists && options.Append ? Path.Combine(destination, $"batch-{batch}") : destination;
            _ = files.ResolveLocal(target);
            var replace = exists && options.Overwrite;
            if (replace)
            {
                ValidateReplacement(files, target, token);
            }

            PublishDirectory(staging, target, replace, token, move);
            AddReturnedFiles(stagedFiles, target, returned);
            return count;
        }
        catch (Exception error)
        {
            failure = error;
            throw;
        }
        finally
        {
            FileReplacement.DeleteStagedDirectory(staging, failure);
        }
    }

    /// <summary>Restores the previous directory if replacement fails.</summary>
    /// <param name="staging">Completed output.</param>
    /// <param name="target">Publication path.</param>
    /// <param name="replace">Whether to replace the existing dataset.</param>
    /// <param name="token">Statement cancellation before publication.</param>
    /// <param name="move">Optional publication rename implementation.</param>
    internal static void PublishDirectory(string staging, string target, bool replace, CancellationToken token, Action<string, string, CancellationToken>? move = null)
    {
        move ??= FileReplacement.MoveDirectory;
        if (!replace)
        {
            move(staging, target, token);
            return;
        }

        var backup = $"{staging}.old";
        move(target, backup, token);
        try
        {
            move(staging, target, token);
        }
        catch (Exception error)
        {
            try
            {
                move(backup, target, CancellationToken.None);
            }
            catch (Exception restoration)
            {
                error.Data["ReactiveDB.BackupRestorationFailure"] = restoration;
                error.Data["ReactiveDB.BackupPath"] = backup;
            }

            throw;
        }

        Directory.Delete(backup, true);
    }

    /// <summary>Maps staged names to published paths after successful publication.</summary>
    /// <param name="staged">Staging-relative file names and counts.</param>
    /// <param name="target">Published directory.</param>
    /// <param name="returned">Destination for file results.</param>
    private static void AddReturnedFiles(List<(string Path, long Count)>? staged, string target, List<(string Path, long Count)>? returned)
    {
        if (staged is null || returned is null)
        {
            return;
        }

        foreach (var (relative, rows) in staged)
        {
            returned.Add((Path.Combine(target, relative), rows));
        }
    }

    /// <summary>Checks the destination before reading data.</summary>
    /// <param name="destination">Validated path.</param>
    /// <param name="options">Requested mode.</param>
    /// <returns>Whether a directory already exists.</returns>
    /// <exception cref="IOException">The destination conflicts with the requested mode.</exception>
    private static bool ValidateDirectory(string destination, SqlTransferOptions options)
    {
        var exists = Directory.Exists(destination);
        if (File.Exists(destination) || (exists && !options.Append && !options.Overwrite))
        {
            throw new IOException("COPY requires a new directory, or an existing directory with APPEND or OVERWRITE.");
        }

        return exists;
    }

    /// <summary>Rejects links and read-only entries before moving the original dataset aside.</summary>
    /// <param name="files">Host grant.</param>
    /// <param name="destination">Existing dataset.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <exception cref="UnauthorizedAccessException">An entry cannot be replaced.</exception>
    private static void ValidateReplacement(SqlFileAccess files, string destination, CancellationToken token)
    {
        var pending = new Stack<string>();
        pending.Push(destination);
        while (pending.TryPop(out var entry))
        {
            token.ThrowIfCancellationRequested();
            var attributes = File.GetAttributes(files.ResolveLocal(entry));
            if ((attributes & FileAttributes.ReadOnly) != 0)
            {
                throw new UnauthorizedAccessException("COPY cannot replace a dataset containing read-only entries.");
            }

            if ((attributes & FileAttributes.Directory) != 0)
            {
                foreach (var child in Directory.EnumerateFileSystemEntries(entry))
                {
                    token.ThrowIfCancellationRequested();
                    pending.Push(child);
                }
            }
        }
    }

    /// <summary>Chooses a suffix readable with automatic compression detection.</summary>
    /// <param name="destination">Requested path.</param>
    /// <param name="options">Transfer settings.</param>
    /// <returns>Data file name.</returns>
    private static string FileName(string destination, SqlTransferOptions options)
    {
        var suffix = SqlTextCompression.Resolve(destination, options) switch
        {
            ParquetCompression.Gzip => ".gz",
            ParquetCompression.Zstandard => ".zst",
            _ => string.Empty,
        };
        return $"part-0{SqlTransferOptions.Extension(options.Format)}{suffix}";
    }

    /// <summary>Projects out partition columns while retaining payload declarations for Parquet.</summary>
    /// <param name="source">Resolved query.</param>
    /// <param name="staging">Private staging directory.</param>
    /// <param name="name">Data file name.</param>
    /// <param name="options">Transfer settings.</param>
    /// <param name="returned">Receives staging-relative file names and counts when requested.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Total rows written.</returns>
    /// <exception cref="FormatException">The requested projection is invalid.</exception>
    private static async ValueTask<long> WriteGroupsAsync(SqlResult source, string staging, string name, SqlTransferOptions options, List<(string Path, long Count)>? returned, CancellationToken token)
    {
        var keys = Array.ConvertAll(options.PartitionBy, key =>
            Array.Find(source.Names, column => column.Equals(key, StringComparison.OrdinalIgnoreCase))
                ?? throw new FormatException($"Unknown PARTITION_BY column '{SqlQuotedNames.Decode(key)}'."));
        var indexes = new List<int>();
        for (var i = 0; i < source.Names.Length; i++)
        {
            if (Array.IndexOf(keys, source.Names[i]) < 0)
            {
                indexes.Add(i);
            }
        }

        if (indexes.Count == 0)
        {
            throw new FormatException("PARTITION_BY requires at least one non-partition column.");
        }

        var ordinals = indexes.ToArray();
        var columns = Array.ConvertAll(ordinals, i => source.Names[i]);
        var types = SqlTableSource.OutputTypes(source.Names.Length, source.Origin);
        var origin = new SqlOrigin(null, Match.Empty, Array.ConvertAll(ordinals, i => types[i]));
        var prefixes = Array.ConvertAll(keys, static key => $"{EncodePartition(key)}=");
        var groups = new Dictionary<string, List<Row>>(StringComparer.Ordinal);
        var count = 0L;
        await using var cursor = source.Rows.GetAsyncEnumerator(token);
        while (await cursor.MoveNextAsync().ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            count++;
            SqlStatementLimits.Active.CheckBuffer(count);
            var row = cursor.Current;
            var directory = staging;
            for (var index = 0; index < keys.Length; index++)
            {
                var key = keys[index];
                var value = row[key] is { } cell ? EncodePartition(Canonical(cell, key)) : SqlFilePartitions.NullPartition;
                directory = Path.Combine(directory, string.Concat(prefixes[index], value));
            }

            ref var group = ref CollectionsMarshal.GetValueRefOrAddDefault(groups, directory, out _);
            group ??= [];
            group.Add(row);
        }

        foreach (var (directory, rows) in groups)
        {
            token.ThrowIfCancellationRequested();
            _ = Directory.CreateDirectory(directory);
            var partition = new SqlResult(columns, rows.ToAsyncEnumerable(), origin);
            var path = Path.Combine(directory, name);
            var written = await WriteAsync(partition, path, options, token).ConfigureAwait(false);
            returned?.Add((Path.GetRelativePath(staging, path), written));
        }

        return count;
    }

    /// <summary>Uses a single case for unescaped bytes so case-folding filesystems cannot merge distinct values.</summary>
    /// <param name="text">Column name or canonical scalar.</param>
    /// <returns>Hive-compatible UTF-8 escapes with no path syntax or trailing dots.</returns>
    private static string EncodePartition(string text)
    {
        var result = new StringBuilder(text.Length);
        foreach (var octet in Utf8.GetBytes(text))
        {
            if (char.IsAsciiLetterLower((char)octet) || char.IsAsciiDigit((char)octet))
            {
                _ = result.Append((char)octet);
            }
            else
            {
                _ = result.Append('%').Append(octet.ToString("X2", CultureInfo.InvariantCulture));
            }
        }

        return result.ToString();
    }
}
