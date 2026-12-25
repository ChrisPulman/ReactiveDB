// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Features.Sources;

/// <summary>Suggests and checks paths of files that do not exist yet.</summary>
internal static class NewFile
{
    /// <summary>Numbers tried before a suggestion is given up.</summary>
    private const int Attempts = 1000;

    /// <summary>Suggests a free path in the folder of another file.</summary>
    /// <param name="path">Existing file.</param>
    /// <param name="purpose">Word added to its name.</param>
    /// <returns>A path that does not exist.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string Beside(string path, string purpose) =>
        Free(Path.GetDirectoryName(path) ?? string.Empty, $"{Path.GetFileNameWithoutExtension(path)} {purpose}", Path.GetExtension(path));

    /// <summary>Suggests a free path in the documents of the user.</summary>
    /// <param name="name">Name without an extension.</param>
    /// <param name="extension">Extension with a period.</param>
    /// <returns>A path that does not exist.</returns>
    internal static string InDocuments(string name, string extension)
    {
        var documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        return Free(Directory.Exists(documents) ? documents : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), name, extension);
    }

    /// <summary>Completes a path that the user entered.</summary>
    /// <param name="path">Entered path.</param>
    /// <param name="extension">Extension added to a name without a suitable one.</param>
    /// <returns>The full path.</returns>
    /// <exception cref="InputException">The folder does not exist or the file exists.</exception>
    internal static string Checked(string path, string extension)
    {
        var full = Path.GetFullPath(path, Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        full = IsSuitable(Path.GetExtension(full), extension) ? full : $"{full}{extension}";
        if (Directory.Exists(full))
        {
            throw new InputException($"{full} is a folder. Add a file name.");
        }

        if (!Directory.Exists(Path.GetDirectoryName(full)))
        {
            throw new InputException($"The folder {Path.GetDirectoryName(full)} does not exist. Create it first, or choose another one.");
        }

        return File.Exists(full) ? throw new InputException($"{Path.GetFileName(full)} already exists in this folder. Choose another name.") : full;
    }

    /// <summary>Reports whether a file with an extension opens as the database that it will contain.</summary>
    /// <param name="extension">Extension that the user wrote, such as <c>.2024</c> in the name sales.2024.</param>
    /// <param name="expected">Usual extension.</param>
    /// <returns>Whether the name can stay as it is.</returns>
    private static bool IsSuitable(string extension, string expected) => extension.Equals(expected, StringComparison.OrdinalIgnoreCase)
        || (expected != SourceFactory.DatabaseExtension && SourceFactory.SqliteExtensions.Contains(extension));

    /// <summary>Adds a number to a name that is taken.</summary>
    /// <param name="folder">Folder.</param>
    /// <param name="name">Name without an extension.</param>
    /// <param name="extension">Extension with a period.</param>
    /// <returns>A path that does not exist.</returns>
    private static string Free(string folder, string name, string extension)
    {
        var path = Path.Combine(folder, $"{name}{extension}");
        for (var number = 2; number < Attempts && Path.Exists(path); number++)
        {
            path = Path.Combine(folder, $"{name} {number}{extension}");
        }

        return path;
    }
}
