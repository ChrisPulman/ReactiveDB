// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text.Json;

namespace ReactiveDB.UI.Data;

/// <summary>Opens the files referenced by a lakehouse table without leaving its directory.</summary>
/// <param name="root">Full table directory.</param>
/// <param name="location">Location prefix recorded by the table's writer, or empty.</param>
internal sealed class TableFiles(string root, string location)
{
    /// <summary>Buffer used for data files.</summary>
    private const int BufferSize = 64 * 1024;

    /// <summary>Reads the original location of an Iceberg table.</summary>
    /// <param name="metadata">Metadata JSON path.</param>
    /// <param name="cancellationToken">Stops the read.</param>
    /// <returns>The recorded location without a trailing separator.</returns>
    internal static async Task<string> IcebergLocationAsync(string metadata, CancellationToken cancellationToken)
    {
        await using var stream = OpenShared(metadata);
        using var document = await JsonDocument.ParseAsync(stream, default, cancellationToken).ConfigureAwait(false);
        return document.RootElement.TryGetProperty(nameof(location), out var value) ? (value.GetString() ?? string.Empty).TrimEnd('/') : string.Empty;
    }

    /// <summary>Opens a file for sequential reading while allowing other readers and writers.</summary>
    /// <param name="path">File path.</param>
    /// <returns>The owned stream.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static FileStream OpenShared(string path) =>
        new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, BufferSize, FileOptions.Asynchronous);

    /// <summary>Resolves a path recorded in table metadata.</summary>
    /// <param name="path">Relative path, or an absolute path below the recorded location.</param>
    /// <param name="cancellationToken">Stops before opening.</param>
    /// <returns>The owned stream.</returns>
    internal ValueTask<Stream> OpenAsync(string path, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return ValueTask.FromResult<Stream>(OpenShared(Resolve(path)));
    }

    /// <summary>Maps a recorded path to a regular file inside the table directory.</summary>
    /// <param name="path">Recorded path.</param>
    /// <returns>The full local path.</returns>
    /// <exception cref="InvalidDataException">The path leaves the table or crosses a link.</exception>
    internal string Resolve(string path)
    {
        var relative = location.Length != 0 && path.StartsWith($"{location}/", StringComparison.Ordinal) ? path[(location.Length + 1)..] : path;
        if (Uri.TryCreate(relative, UriKind.Absolute, out var uri) && uri.IsFile)
        {
            relative = uri.LocalPath;
        }

        var full = Path.GetFullPath(relative, root);
        if (!File.Exists(full))
        {
            full = Path.GetFullPath(Uri.UnescapeDataString(relative), root);
        }

        var prefix = Path.EndsInDirectorySeparator(root) ? root : $"{root}{Path.DirectorySeparatorChar}";
        if (!full.StartsWith(prefix, StringComparison.Ordinal))
        {
            throw new InvalidDataException($"The table refers to '{path}', which is outside its directory. Copy the complete table to a local directory.");
        }

        return CrossesLink(full) ? throw new InvalidDataException($"The table refers to '{path}' through a link, which is not followed.") : full;
    }

    /// <summary>Checks every path component below the table directory.</summary>
    /// <param name="path">Full path inside the table.</param>
    /// <returns>Whether any component is a link.</returns>
    private bool CrossesLink(string path)
    {
        for (FileSystemInfo? entry = new FileInfo(path); entry is not null && entry.FullName.Length > root.Length; entry = Directory.GetParent(entry.FullName))
        {
            if (entry.LinkTarget is not null)
            {
                return true;
            }
        }

        return false;
    }
}
