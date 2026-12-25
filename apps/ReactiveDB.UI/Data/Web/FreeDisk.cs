// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Web;

/// <summary>Checks a folder before a long download, so that it does not fail at its end.</summary>
internal static class FreeDisk
{
    /// <summary>Space that stays free for the system and other programs.</summary>
    private const long Reserve = 64L * 1024 * 1024;

    /// <summary>Checks that a folder exists, accepts files and has enough space.</summary>
    /// <param name="folder">Full path.</param>
    /// <param name="bytes">Size of the files.</param>
    /// <exception cref="InputException">The folder does not exist, its disk is too full, or it accepts no files.</exception>
    internal static void Check(string folder, long bytes)
    {
        if (!Directory.Exists(folder))
        {
            throw new InputException($"The folder {folder} does not exist. Choose another one.");
        }

        if (Free(folder) is { } free && free - Reserve < bytes)
        {
            throw new InputException($"The disk of this folder has {StatusText.Size(free)} left, and the download needs {StatusText.Size(bytes)}. Choose a folder on another disk.");
        }

        // Only an attempt tells whether the folder accepts files.
        try
        {
            File.Create(Path.Combine(folder, $"{Guid.NewGuid():N}.partial"), 1, FileOptions.DeleteOnClose).Dispose();
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            throw new InputException($"No file can be stored in {folder}. Choose another folder.", error);
        }
    }

    /// <summary>Measures the free space.</summary>
    /// <param name="folder">Folder.</param>
    /// <returns>Bytes, or null when the system does not tell it, as for some network folders.</returns>
    private static long? Free(string folder)
    {
        try
        {
            return new DriveInfo(folder).AvailableFreeSpace;
        }
        catch (Exception error) when (error is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
