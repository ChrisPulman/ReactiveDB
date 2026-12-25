// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Files;

/// <summary>Finds the place that a path with links leads to, because file functions refuse paths that pass through links.</summary>
internal static class LinkedPath
{
    /// <summary>Most links that are followed, which ends circles.</summary>
    private const int MaximumLinks = 40;

    /// <summary>Follows every link in a path.</summary>
    /// <param name="path">Full path, on Windows with either separator.</param>
    /// <returns>The real path. It is unchanged when it has no links or when one of them cannot be read.</returns>
    internal static string Resolve(string path)
    {
        try
        {
            var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
            for (var count = 0; count < MaximumLinks; count++)
            {
                if (Follow(full) is not { } next)
                {
                    return full;
                }

                full = next;
            }

            return path;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // The file itself reports what is wrong when it is opened.
            return path;
        }
    }

    /// <summary>Replaces the first link of a path.</summary>
    /// <param name="path">Full path.</param>
    /// <returns>The new path, or null when there is no link.</returns>
    private static string? Follow(string path)
    {
        var start = Path.GetPathRoot(path)!.Length;
        while (start < path.Length)
        {
            var length = path.AsSpan(start).IndexOf(Path.DirectorySeparatorChar);
            var end = length < 0 ? path.Length : start + length;
            var part = path[..end];
            FileSystemInfo entry = Directory.Exists(part) ? new DirectoryInfo(part) : new FileInfo(part);
            if (entry.LinkTarget is { } target)
            {
                return Path.GetFullPath(target, Path.GetDirectoryName(part)!) + path[end..];
            }

            start = end + 1;
        }

        return null;
    }
}
