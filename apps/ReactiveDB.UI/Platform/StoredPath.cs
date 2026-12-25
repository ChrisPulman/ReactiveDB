// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Enumeration;

namespace ReactiveDB.UI.Platform;

/// <summary>Writes paths with the names that the file system stores. Windows and macOS find a file by any spelling, but what the application remembers about it is found by one text.</summary>
internal static class StoredPath
{
    /// <summary>Length of the root of a Windows drive, such as <c>C:\</c>.</summary>
    private const int DriveLength = 3;

    /// <summary>Hidden and protected folders can be part of a path as well.</summary>
    private static readonly EnumerationOptions Entries = new() { AttributesToSkip = FileAttributes.None };

    /// <summary>Gets how the operating system compares the names of files.</summary>
    internal static StringComparison Comparison => OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;

    /// <summary>Completes a path and writes it with the stored names.</summary>
    /// <param name="path">Path as it was typed, dropped or passed to the application.</param>
    /// <returns>The full path without a separator at its end.</returns>
    internal static string Full(string path)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        return OperatingSystem.IsLinux() ? full : Read(full);
    }

    /// <summary>Completes a path and writes it with the stored names, on a worker thread because the drive can be slow.</summary>
    /// <param name="path">Path as it was typed, dropped or passed to the application.</param>
    /// <returns>The full path without a separator at its end.</returns>
    internal static Task<string> FullAsync(string path) => OperatingSystem.IsLinux() ? Task.FromResult(Full(path)) : Task.Run(() => Full(path));

    /// <summary>Replaces the names of a path by the stored ones.</summary>
    /// <param name="full">Full path.</param>
    /// <returns>The path. Parts that do not exist or cannot be listed stay as they are.</returns>
    internal static string Read(string full)
    {
        var root = Path.GetPathRoot(full)!;
        var result = root.Length == DriveLength ? root.ToUpperInvariant() : root;
        foreach (var name in full[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            result = Path.Combine(result, Find(result, name) ?? name);
        }

        return result;
    }

    /// <summary>Finds the stored name of an entry.</summary>
    /// <param name="folder">Folder.</param>
    /// <param name="name">Name in any spelling.</param>
    /// <returns>The same name if it exists, otherwise one that differs in case only, or null.</returns>
    private static string? Find(string folder, string name)
    {
        try
        {
            var entries = new FileSystemEnumerable<string>(folder, static (ref entry) => entry.FileName.ToString(), Entries)
            {
                ShouldIncludePredicate = (ref entry) => entry.FileName.Equals(name, StringComparison.OrdinalIgnoreCase),
            };
            string? similar = null;
            foreach (var entry in entries)
            {
                if (entry == name)
                {
                    return name;
                }

                similar ??= entry;
            }

            return similar;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // Many folders above the one of the user can be passed but not listed.
            return null;
        }
    }
}
