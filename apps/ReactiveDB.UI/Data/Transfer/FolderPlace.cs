// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Transfer;

/// <summary>Place of a folder with an exported database, as a statement needs it.</summary>
/// <param name="Parent">Existing folder that holds it, without links in its last part.</param>
/// <param name="Name">Name in that folder.</param>
internal readonly record struct FolderPlace(string Parent, string Name)
{
    /// <summary>Character that ends the first part of an address on the web.</summary>
    private const char Scheme = ':';

    /// <summary>Characters that a statement reads as a pattern.</summary>
    private static readonly SearchValues<char> Patterns = SearchValues.Create("*?[{");

    /// <summary>Gets the complete path.</summary>
    internal string Path => System.IO.Path.Combine(Parent, Name);

    /// <summary>Gets the name as a text in a statement.</summary>
    internal string Literal => $"'{Name.Replace("'", "''", StringComparison.Ordinal)}'";

    /// <summary>Finds the place of a folder. The user has chosen it, so the folder itself and the one around it can be links.</summary>
    /// <param name="path">Folder, which does not have to exist.</param>
    /// <returns>Place.</returns>
    /// <exception cref="InputException">Statements cannot use the folder.</exception>
    internal static FolderPlace Of(string path)
    {
        var full = Follow(System.IO.Path.TrimEndingDirectorySeparator(System.IO.Path.GetFullPath(path)));
        var name = System.IO.Path.GetFileName(full);
        if (System.IO.Path.GetDirectoryName(full) is not { } parent || Follow(parent) is not { } place || place == System.IO.Path.GetPathRoot(place))
        {
            throw new InputException("A folder directly on a drive cannot be used. Put it into another folder first.");
        }

        // A statement also takes 'backup:2026' for an address on the web.
        return name.AsSpan().ContainsAny(Patterns) || (name.Contains(Scheme, StringComparison.Ordinal) && Uri.CheckSchemeName(name.Split(Scheme)[0]))
            ? throw new InputException($"The folder '{name}' needs another name. It cannot contain * ? [ {{ and cannot start like an address, such as web:.")
            : new(place, name);
    }

    /// <summary>Finds the folder behind a link. A whole drive is no link, and Windows refuses the question.</summary>
    /// <param name="path">Full path.</param>
    /// <returns>The same path when it is no link.</returns>
    private static string Follow(string path) => path != System.IO.Path.GetPathRoot(path) && Directory.Exists(path) && Directory.ResolveLinkTarget(path, true) is { } target
        ? System.IO.Path.TrimEndingDirectorySeparator(target.FullName)
        : path;
}
