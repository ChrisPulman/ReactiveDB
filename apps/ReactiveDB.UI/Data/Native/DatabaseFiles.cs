// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Globalization;
using ReactiveDB.UI.Platform;

namespace ReactiveDB.UI.Data.Native;

/// <summary>The files that make up one database: the database file and the segments of its change log.</summary>
internal static class DatabaseFiles
{
    /// <summary>Extension of the directory and of the files that hold the change log.</summary>
    private const string LogExtension = ".wal";

    /// <summary>Extension of the empty file that marks an open database.</summary>
    private const string LockExtension = ".lock";

    /// <summary>Error of Linux and macOS for a volume without write access.</summary>
    private const int ReadOnlyVolume = 30;

    /// <summary>Error of Windows for a disk without write access.</summary>
    private const int ReadOnlyDisk = unchecked((int)0x80070013);

    /// <summary>Text before the version in files that start with JSON.</summary>
    private const string VersionPrefix = "[\"ReactiveDB/Checkpoint";

    /// <summary>Bytes read to find the version.</summary>
    private const int HeaderLength = 512;

    /// <summary>Distance between the two headers of an incremental file.</summary>
    private const int IncrementalPage = 16 * 1024;

    /// <summary>Offset of the version in an incremental header.</summary>
    private const int IncrementalVersion = 40;

    /// <summary>Gets the first bytes of an incremental file.</summary>
    private static ReadOnlySpan<byte> IncrementalMagic => "RDBRX003"u8;

    /// <summary>Gets the directory of the change log.</summary>
    /// <param name="path">Database path.</param>
    /// <returns>The directory, which may not exist.</returns>
    internal static string Log(string path) => path + LogExtension;

    /// <summary>Lists the segments of the change log.</summary>
    /// <param name="path">Database path.</param>
    /// <returns>Segments by version.</returns>
    internal static SortedDictionary<long, FileInfo> Segments(string path)
    {
        var result = new SortedDictionary<long, FileInfo>();
        var log = new DirectoryInfo(Log(path));
        if (!log.Exists)
        {
            return result;
        }

        foreach (var file in log.EnumerateFiles($"*{LogExtension}"))
        {
            if (long.TryParse(Path.GetFileNameWithoutExtension(file.Name), NumberStyles.None, CultureInfo.InvariantCulture, out var version))
            {
                result.Add(version, file);
            }
        }

        return result;
    }

    /// <summary>Measures the change log.</summary>
    /// <param name="path">Database path.</param>
    /// <returns>Its size and the number of its files.</returns>
    internal static (long Bytes, int Segments) Measure(string path)
    {
        long bytes = 0;
        var segments = Segments(path);
        foreach (var segment in segments.Values)
        {
            bytes += segment.Length;
        }

        return (bytes, segments.Count);
    }

    /// <summary>Reads the version stored in the database file, without the change log.</summary>
    /// <param name="path">Database path.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The version, or null when the file does not say it.</returns>
    internal static async ValueTask<long?> BaseVersionAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = TableFiles.OpenShared(path);
        var header = new byte[IncrementalPage + HeaderLength];
        var length = await stream.ReadAtLeastAsync(header, header.Length, false, cancellationToken).ConfigureAwait(false);
        return header.AsSpan().StartsWith(IncrementalMagic) ? Incremental(header) : Json(header.AsSpan(0, Math.Min(length, HeaderLength)));
    }

    /// <summary>Copies the database and its change log up to a version. The caller keeps writers and checkpoints away.</summary>
    /// <param name="path">Database path.</param>
    /// <param name="destination">New database path.</param>
    /// <param name="version">Last version to copy.</param>
    /// <param name="cancellationToken">Stops copying.</param>
    /// <returns>Completion of the copy.</returns>
    internal static async Task CopyAsync(string path, string destination, long version, CancellationToken cancellationToken)
    {
        if (File.Exists(path))
        {
            await CopyFileAsync(path, destination, cancellationToken).ConfigureAwait(false);
        }

        var log = Directory.CreateDirectory(Log(destination)).FullName;
        foreach (var (number, segment) in Segments(path))
        {
            if (number <= version)
            {
                await CopyFileAsync(segment.FullName, Path.Combine(log, segment.Name), cancellationToken).ConfigureAwait(false);
            }
        }
    }

    /// <summary>Refuses to replace a database that has files of its own.</summary>
    /// <param name="path">Chosen path.</param>
    /// <exception cref="IOException">The path belongs to a database that is open or has a change log.</exception>
    internal static void CheckReplaceable(string path)
    {
        if (Segments(path).Count != 0 || IsLocked(path))
        {
            throw new IOException($"'{Path.GetFileName(path)}' is a database that is open or has changes in its log. Choose another file.");
        }
    }

    /// <summary>Removes the lock file left by a failed attempt to create a database.</summary>
    /// <param name="path">Path of the database that was not created.</param>
    internal static void DeleteStaleLock(string path)
    {
        if (!File.Exists(path) && !IsLocked(path))
        {
            File.Delete(path + LockExtension);
        }
    }

    /// <summary>Reports whether a database was not opened because this program may not write beside it.</summary>
    /// <param name="error">Failure to open it.</param>
    /// <returns>Whether permission is missing or the disk is read-only.</returns>
    internal static bool IsProtected(Exception error) => error is UnauthorizedAccessException or IOException { HResult: ReadOnlyVolume or ReadOnlyDisk };

    /// <summary>Reports whether a program has a database open.</summary>
    /// <param name="path">Database path.</param>
    /// <returns>Whether its lock is held.</returns>
    internal static bool IsLocked(string path)
    {
        var name = path + LockExtension;
        if (!File.Exists(name))
        {
            return false;
        }

        try
        {
            using var handle = File.OpenHandle(name, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            return false;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return !IsProtected(error);
        }
    }

    /// <summary>Copies one file.</summary>
    /// <param name="source">Existing file.</param>
    /// <param name="destination">New file.</param>
    /// <param name="cancellationToken">Stops copying.</param>
    /// <returns>Completion of the copy.</returns>
    private static async Task CopyFileAsync(string source, string destination, CancellationToken cancellationToken)
    {
        await using var input = TableFiles.OpenShared(source);
        await using var output = AtomicFile.CreateLike(destination, source);
        await input.CopyToAsync(output, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Reads the newer of the two versions in an incremental file.</summary>
    /// <param name="header">Start of the file.</param>
    /// <returns>The version.</returns>
    private static long Incremental(ReadOnlySpan<byte> header)
    {
        var first = BinaryPrimitives.ReadInt64LittleEndian(header[IncrementalVersion..]);
        var second = header[IncrementalPage..];
        return second.StartsWith(IncrementalMagic) ? Math.Max(first, BinaryPrimitives.ReadInt64LittleEndian(second[IncrementalVersion..])) : first;
    }

    /// <summary>Reads the version that follows the format name.</summary>
    /// <param name="header">Start of the file, which can begin with binary data.</param>
    /// <returns>The version, or null.</returns>
    private static long? Json(ReadOnlySpan<byte> header)
    {
        var text = System.Text.Encoding.Latin1.GetString(header);
        var start = text.IndexOf(VersionPrefix, StringComparison.Ordinal);
        var comma = start < 0 ? -1 : text.IndexOf(',', start);
        var end = comma < 0 ? -1 : text.IndexOf(',', comma + 1);
        return end > 0 && long.TryParse(text.AsSpan(comma + 1, end - comma - 1), NumberStyles.None, CultureInfo.InvariantCulture, out var version) ? version : null;
    }
}
