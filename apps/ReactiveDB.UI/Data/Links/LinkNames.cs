// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Links;

/// <summary>Reads operation names from an editor. A server accepts these names and no SQL.</summary>
internal static class LinkNames
{
    /// <summary>Longest name that a server accepts.</summary>
    internal const int MaximumLength = 128;

    /// <summary>Splits a script into names. Semicolons and line breaks separate them, and lines that start with two hyphens are comments.</summary>
    /// <param name="text">Editor text.</param>
    /// <returns>Names in order.</returns>
    /// <exception cref="ArgumentException">The text is not a list of names.</exception>
    internal static List<string> Split(string text)
    {
        var names = new List<string>();
        foreach (var line in text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (line.StartsWith("--", StringComparison.Ordinal))
            {
                continue;
            }

            foreach (var name in line.Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            {
                const string error = "A database link runs only the operations that its server offers. Enter the name of an operation instead of SQL.";
                names.Add(IsValid(name) ? name : throw new ArgumentException(error, nameof(text)));
            }
        }

        return names;
    }

    /// <summary>Reports whether a server can offer an operation under a name.</summary>
    /// <param name="name">Candidate.</param>
    /// <returns>Whether every character is allowed.</returns>
    internal static bool IsValid(string name)
    {
        foreach (var character in name)
        {
            if (!char.IsAsciiLetterOrDigit(character) && character is not ('.' or '_' or '-'))
            {
                return false;
            }
        }

        return name.Length is > 0 and <= MaximumLength;
    }
}
