// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;
using System.Text;

namespace ReactiveDB.Tests;

/// <summary>Owns a database file whose recorded time zone release a test can change.</summary>
internal sealed class ZoneReleaseFile : IDisposable
{
    /// <summary>Release embedded in the library.</summary>
    internal const string Embedded = "2025b";

    /// <summary>Release of the pinned fixtures.</summary>
    internal const string Other = "2024b";

    /// <summary>Private folder.</summary>
    private readonly TransferRoot _root = new();

    /// <summary>Gets the checkpoint path.</summary>
    internal string Path => _root.Combine("zones.dbrx");

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => _root.Dispose();

    /// <summary>Copies a pinned checkpoint and the segments of its journal.</summary>
    /// <param name="name">Fixture name without the extension.</param>
    /// <param name="segments">Journal versions to copy.</param>
    /// <returns>Private copy.</returns>
    internal static ZoneReleaseFile Copy(string name, params int[] segments)
    {
        var result = new ZoneReleaseFile();
        File.Copy(Fixture($"{name}.dbrx"), result.Path);
        _ = Directory.CreateDirectory($"{result.Path}.wal");
        foreach (var segment in segments)
        {
            File.Copy(Fixture($"{name}.{segment:D2}.wal"), result.Segment(segment));
        }

        return result;
    }

    /// <summary>Reads one text column.</summary>
    /// <param name="database">Open database.</param>
    /// <param name="sql">Query with one column.</param>
    /// <returns>Values joined by a vertical bar.</returns>
    internal static async Task<string> ReadAsync(DatabaseFile database, string sql)
    {
        var values = new List<string>();
        await foreach (var row in database.Current.QuerySql(sql, CancellationToken.None))
        {
            values.Add(string.Concat(row.Values));
        }

        return string.Join('|', values);
    }

    /// <summary>Records another release in the checkpoint or a segment, with a valid checksum.</summary>
    /// <param name="path">Checkpoint or segment path.</param>
    /// <param name="edits">Further text replacements.</param>
    /// <returns>Rewritten payload.</returns>
    /// <exception cref="InvalidOperationException">The payload does not contain an expected text.</exception>
    internal static async Task<string> RecordAsync(string path, params (string From, string To)[] edits)
    {
        var payload = (await PayloadAsync(path)).Replace(Embedded, Other, StringComparison.Ordinal);
        foreach (var (from, to) in edits)
        {
            payload = payload.Contains(from, StringComparison.Ordinal)
                ? payload.Replace(from, to, StringComparison.Ordinal)
                : throw new InvalidOperationException($"The payload does not contain {from}: {payload}");
        }

        var bytes = Encoding.UTF8.GetBytes(payload);
        await File.WriteAllBytesAsync(path, [.. SHA256.HashData(bytes), .. bytes]);
        return payload;
    }

    /// <summary>Reads the text after the checksum.</summary>
    /// <param name="path">Checkpoint or segment path.</param>
    /// <returns>JSON payload.</returns>
    internal static async Task<string> PayloadAsync(string path) =>
        Encoding.UTF8.GetString((await File.ReadAllBytesAsync(path)).AsSpan(SHA256.HashSizeInBytes));

    /// <summary>Runs statements in one session and closes the file.</summary>
    /// <param name="statements">SQL statements, where CHECKPOINT requests a checkpoint.</param>
    /// <returns>Version after the last statement.</returns>
    internal async Task<long> RunAsync(params string[] statements)
    {
        await using var database = await OpenAsync();
        foreach (var statement in statements)
        {
            if (statement == "CHECKPOINT")
            {
                await database.CheckpointAsync(CancellationToken.None);
            }
            else
            {
                _ = await database.ExecuteSqlAsync(statement, CancellationToken.None);
            }
        }

        return database.Current.Version;
    }

    /// <summary>Opens the file.</summary>
    /// <returns>Open database.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal ValueTask<DatabaseFile> OpenAsync() => DatabaseFile.OpenAsync(Path, new(), CancellationToken.None);

    /// <summary>Opens the file and reads one text column.</summary>
    /// <param name="sql">Query with one column.</param>
    /// <returns>Values joined by a vertical bar.</returns>
    internal async Task<string> ReadAsync(string sql)
    {
        await using var database = await OpenAsync();
        return await ReadAsync(database, sql);
    }

    /// <summary>Gets the path of one journal segment.</summary>
    /// <param name="version">Database version.</param>
    /// <returns>Segment path.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string Segment(long version) => System.IO.Path.Combine($"{Path}.wal", $"{version:D20}.wal");

    /// <summary>Locates a pinned file from the test output directory.</summary>
    /// <param name="name">File name.</param>
    /// <returns>Fixture path.</returns>
    /// <exception cref="DirectoryNotFoundException">The repository folder cannot be found.</exception>
    private static string Fixture(string name)
    {
        var folder = System.IO.Path.Combine("tests", "ReactiveDB.Tests", "Fixtures", "ZoneRelease");
        var directory = AppContext.BaseDirectory;
        while (!Directory.Exists(System.IO.Path.Combine(directory, folder)))
        {
            directory = System.IO.Path.GetDirectoryName(directory) ?? throw new DirectoryNotFoundException(folder);
        }

        return System.IO.Path.Combine(directory, folder, name);
    }
}
