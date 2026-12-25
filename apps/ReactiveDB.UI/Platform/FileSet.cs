// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Platform;

/// <summary>Puts complete files in place together. When one of them cannot be put in place, the others get their earlier content back.</summary>
internal static class FileSet
{
    /// <summary>Moves temporary files to their final paths.</summary>
    /// <param name="files">Temporary files with their final paths.</param>
    /// <param name="replaces">Whether existing files can be replaced.</param>
    /// <exception cref="InputException">A file could not be put in place. The message tells the state of the other files.</exception>
    internal static void Place(IReadOnlyList<(string Temporary, string Path)> files, bool replaces)
    {
        var placed = new List<(string Path, string? Earlier)>(files.Count);
        foreach (var (temporary, path) in files)
        {
            var target = replaces ? AtomicFile.Resolve(path) : path;
            var earlier = files.Count > 1 && replaces && File.Exists(target) ? $"{target}.{Guid.NewGuid():N}.old" : null;
            try
            {
                Place(temporary, target, earlier, replaces);
                placed.Add((target, earlier));
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                if (earlier is not null)
                {
                    placed.Add((target, earlier));
                }

                throw Undo(path, placed, error);
            }
        }

        foreach (var (_, earlier) in placed)
        {
            _ = earlier is null || TryRemove(earlier);
        }
    }

    /// <summary>Moves one temporary file to its final path.</summary>
    /// <param name="temporary">Temporary file.</param>
    /// <param name="target">Final path, which is not a link.</param>
    /// <param name="earlier">Path that keeps the earlier file, or null when it is not needed.</param>
    /// <param name="replaces">Whether an existing file can be replaced.</param>
    private static void Place(string temporary, string target, string? earlier, bool replaces)
    {
        if (earlier is not null)
        {
            AtomicFile.CopyRights(target, temporary);
            File.Move(target, earlier);
        }
        else if (replaces)
        {
            AtomicFile.Replace(temporary, target);
            return;
        }

        File.Move(temporary, target);
    }

    /// <summary>Gives the files that were put in place their earlier content back, and removes the ones that are new.</summary>
    /// <param name="path">File that could not be put in place.</param>
    /// <param name="placed">Files that were changed, with the paths that keep their earlier content.</param>
    /// <param name="error">Reason.</param>
    /// <returns>The complete message.</returns>
    private static InputException Undo(string path, List<(string Path, string? Earlier)> placed, Exception error)
    {
        var changed = new List<string>();
        foreach (var (target, earlier) in placed)
        {
            if (earlier is null)
            {
                if (!TryRemove(target))
                {
                    changed.Add($"'{Path.GetFileName(target)}' is new");
                }
            }
            else if (!TryRestore(target, earlier))
            {
                changed.Add($"the earlier content of '{Path.GetFileName(target)}' is in '{Path.GetFileName(earlier)}'");
            }
        }

        var state = changed.Count == 0 ? "No file was changed." : $"Some files could not be set back: {string.Join(", ", changed)}.";
        return new($"'{Path.GetFileName(path)}' could not be written. {state} Close programs that use the file, and check that you can change it. {error.Message}", error);
    }

    /// <summary>Gives a file its earlier content back.</summary>
    /// <param name="target">The file.</param>
    /// <param name="earlier">Path that keeps the earlier content. Nothing is there when the file was never moved.</param>
    /// <returns>Whether the file has its earlier content.</returns>
    private static bool TryRestore(string target, string earlier)
    {
        try
        {
            if (File.Exists(earlier))
            {
                File.Move(earlier, target, overwrite: true);
            }

            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>Removes a file.</summary>
    /// <param name="path">The file.</param>
    /// <returns>Whether it is gone.</returns>
    private static bool TryRemove(string path)
    {
        try
        {
            File.Delete(path);
            return true;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
