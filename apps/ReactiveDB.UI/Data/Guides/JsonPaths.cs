// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;
using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Guides;

/// <summary>Writes the places of values in documents, for people and for the functions of each source.</summary>
internal static class JsonPaths
{
    /// <summary>Text for the document itself.</summary>
    internal const string Root = "$";

    /// <summary>Adds a name to a place.</summary>
    /// <param name="path">Place of the object, or <see cref="Root"/>.</param>
    /// <param name="name">Name within the object.</param>
    /// <returns>The place, such as address.city. Names with other characters than letters and digits have quotes.</returns>
    internal static string Add(string path, string name)
    {
        var isPlain = true;
        foreach (var letter in name)
        {
            isPlain = isPlain && (char.IsAsciiLetterOrDigit(letter) || letter == '_');
        }

        var text = isPlain ? name : $"\"{name}\"";
        return path == Root ? text : $"{path}.{text}";
    }

    /// <summary>Writes a place for the functions of most sources.</summary>
    /// <param name="path">Place.</param>
    /// <returns>A path such as $."address"."city".</returns>
    internal static string Write(string path)
    {
        var result = new StringBuilder(Root);
        foreach (var name in Split(path))
        {
            _ = result.Append(".\"").Append(name).Append('"');
        }

        return result.ToString();
    }

    /// <summary>Writes a place for the operators of PostgreSQL.</summary>
    /// <param name="path">Place.</param>
    /// <returns>A list such as {"address","city"}.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string WriteList(string path) => $"{{{SqlList.Join(Split(path), static name => $"\"{name}\"", ",")}}}";

    /// <summary>Separates the names of a place.</summary>
    /// <param name="path">Place.</param>
    /// <returns>Names from the outside to the inside.</returns>
    private static List<string> Split(string path)
    {
        var names = new List<string>();
        if (path == Root)
        {
            return names;
        }

        var name = new StringBuilder();
        var isQuoted = false;
        foreach (var letter in path)
        {
            if (letter == '"')
            {
                isQuoted = !isQuoted;
            }
            else if (letter == '.' && !isQuoted)
            {
                names.Add(name.ToString());
                _ = name.Clear();
            }
            else
            {
                _ = name.Append(letter);
            }
        }

        names.Add(name.ToString());
        return names;
    }
}
