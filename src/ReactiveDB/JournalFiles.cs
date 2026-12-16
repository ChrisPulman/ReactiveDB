// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;

namespace ReactiveDB;

/// <summary>Manages immutable commit files associated with one database checkpoint.</summary>
internal static class JournalFiles
{
    /// <summary>Creates the log directory and selects a fixed-width segment name.</summary>
    /// <param name="path">Database checkpoint.</param>
    /// <param name="version">New commit number.</param>
    /// <returns>Final segment path.</returns>
    internal static string Destination(string path, long version)
    {
        var directory = Directory.CreateDirectory($"{path}.wal");
        return Path.Combine(directory.FullName, $"{version:D20}.wal");
    }

    /// <summary>Recovers a contiguous sequence of fully published transactions.</summary>
    /// <param name="path">Database checkpoint.</param>
    /// <param name="schema">Registered codecs.</param>
    /// <param name="snapshot">Last checkpoint state.</param>
    /// <param name="cancellationToken">Cancels recovery.</param>
    /// <returns>The final committed catalog.</returns>
    /// <exception cref="InvalidDataException">The journal has a gap or its checkpoint is missing.</exception>
    internal static async ValueTask<DatabaseSnapshot> RecoverAsync(string path, DatabaseSchema schema, DatabaseSnapshot snapshot, CancellationToken cancellationToken)
    {
        foreach (var (version, file) in Segments(path))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (version <= snapshot.Version)
            {
                continue;
            }

            if (snapshot.Version == 0 || version != snapshot.Version + 1)
            {
                throw new InvalidDataException("Missing checkpoint or intermediate journal segment.");
            }

            using var document = await ReadAsync(file, cancellationToken).ConfigureAwait(false);
            snapshot = schema.Replay(document.RootElement, snapshot, cancellationToken);
        }

        return snapshot;
    }

    /// <summary>Removes segments covered by the replacement checkpoint.</summary>
    /// <param name="path">Database checkpoint.</param>
    /// <param name="version">Highest checkpointed transaction.</param>
    internal static void Prune(string path, long version)
    {
        foreach (var (number, file) in Segments(path))
        {
            if (number > version)
            {
                break;
            }

            File.Delete(file);
        }
    }

    /// <summary>Checks the entire file before invoking a codec.</summary>
    /// <param name="path">Journal segment or checkpoint.</param>
    /// <param name="cancellationToken">Cancels file input.</param>
    /// <returns>Owned JSON document with a verified payload.</returns>
    /// <exception cref="InvalidDataException">Truncated or corrupted file.</exception>
    internal static async ValueTask<JsonDocument> ReadAsync(string path, CancellationToken cancellationToken)
    {
        var bytes = await File.ReadAllBytesAsync(path, cancellationToken).ConfigureAwait(false);
        const int size = SHA256.HashSizeInBytes;
        if (bytes.Length <= size || !SHA256.HashData(bytes.AsSpan(size)).AsSpan().SequenceEqual(bytes.AsSpan(0, size)))
        {
            throw new InvalidDataException("Incomplete or corrupt ReactiveDB checkpoint or journal segment.");
        }

        return JsonDocument.Parse(bytes.AsMemory(size));
    }

    /// <summary>Enumerates only published segments in commit order. Staging files end in .tmp.</summary>
    /// <param name="path">Database checkpoint.</param>
    /// <returns>Version and full path of each segment.</returns>
    /// <exception cref="InvalidDataException">Malformed segment name.</exception>
    private static SortedDictionary<long, string> Segments(string path)
    {
        var directory = $"{path}.wal";
        var files = new SortedDictionary<long, string>();
        if (!Directory.Exists(directory))
        {
            return files;
        }

        foreach (var file in Directory.EnumerateFiles(directory, "*.wal"))
        {
            var name = Path.GetFileNameWithoutExtension(file);
            const int digits = 20;
            if (name.Length != digits || !long.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out var version))
            {
                throw new InvalidDataException("Invalid ReactiveDB journal segment name.");
            }

            files.Add(version, file);
        }

        return files;
    }
}
