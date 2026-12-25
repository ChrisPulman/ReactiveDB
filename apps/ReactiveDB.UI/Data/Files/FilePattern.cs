// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB.UI.Data.Files;

/// <summary>A pattern for paths: <c>*</c> stands for any part of a name, <c>?</c> for one character, <c>[a-z]</c> for one of several, and <c>**</c> for any directories.</summary>
/// <param name="pattern">Pattern with slashes, relative to a directory.</param>
internal sealed class FilePattern(string pattern)
{
    /// <summary>Characters that make a path a pattern.</summary>
    private const string Wildcards = "*?[";

    /// <summary>Characters that a query only accepts in brackets. Braces are refused without them, although they mean nothing in a pattern.</summary>
    private const string Reserved = $"{Wildcards}{{";

    /// <summary>Component that stands for any directories.</summary>
    private const string AnyDirectories = "**";

    /// <summary>Length of a reserved character that is written as an ordinary character, such as <c>[*]</c>.</summary>
    private const int LiteralLength = 3;

    /// <summary>Components of the pattern.</summary>
    private readonly string[] _parts = pattern.Replace('\\', '/').Split('/');

    /// <summary>Reports whether a path looks like a pattern.</summary>
    /// <param name="path">Path.</param>
    /// <returns>Whether it has a wildcard.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool HasWildcards(string path) => path.AsSpan().ContainsAny(Wildcards);

    /// <summary>Reports whether a path has characters that a query does not read as they are.</summary>
    /// <param name="path">Path.</param>
    /// <returns>Whether a pattern cannot start with this path.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool HasReserved(string path) => path.AsSpan().ContainsAny(Reserved);

    /// <summary>Writes a path so that SQL file functions read exactly this file, even when its name looks like a pattern.</summary>
    /// <param name="path">Relative path.</param>
    /// <returns>Quoted text.</returns>
    internal static string Literal(string path)
    {
        if (!HasReserved(path))
        {
            return SqlName.Literal(path);
        }

        var output = new StringBuilder(path.Length + LiteralLength);
        foreach (var character in path)
        {
            _ = Reserved.Contains(character, StringComparison.Ordinal) ? output.Append('[').Append(character).Append(']') : output.Append(character);
        }

        return SqlName.Literal(output.ToString());
    }

    /// <summary>Reads a path in a SQL file function.</summary>
    /// <param name="text">Path or pattern.</param>
    /// <returns>The path of the only file that it stands for, or null when it is a pattern.</returns>
    internal static string? Single(string text)
    {
        var output = new StringBuilder(text.Length);
        for (var index = 0; index < text.Length; index++)
        {
            if (!Wildcards.Contains(text[index], StringComparison.Ordinal))
            {
                _ = output.Append(text[index]);
                continue;
            }

            if (text.AsSpan(index) is not ['[', var literal, ']', ..] || !Reserved.Contains(literal, StringComparison.Ordinal))
            {
                return null;
            }

            _ = output.Append(literal);
            index += LiteralLength - 1;
        }

        return output.ToString();
    }

    /// <summary>Compares a path with the pattern. The case of letters matters.</summary>
    /// <param name="path">Relative path with slashes.</param>
    /// <returns>Whether it matches, or is written in the same way.</returns>
    internal bool IsMatch(string path)
    {
        if (path == pattern)
        {
            return true;
        }

        var names = path.Split('/');
        var (name, part, retry, taken) = (0, 0, -1, 0);
        while (name < names.Length)
        {
            if (part < _parts.Length && _parts[part] == AnyDirectories)
            {
                part++;
                (retry, taken) = (part, name);
            }
            else if (part < _parts.Length && IsMatch(names[name], _parts[part]))
            {
                name++;
                part++;
            }
            else if (retry >= 0)
            {
                name = ++taken;
                part = retry;
            }
            else
            {
                return false;
            }
        }

        return part == _parts.Length;
    }

    /// <summary>Compares one name with one component.</summary>
    /// <param name="name">Name of a file or directory.</param>
    /// <param name="part">Component of the pattern.</param>
    /// <returns>Whether the whole name matches.</returns>
    private static bool IsMatch(ReadOnlySpan<char> name, ReadOnlySpan<char> part)
    {
        var (index, next, retry, taken) = (0, 0, -1, 0);
        while (index < name.Length)
        {
            if (next < part.Length && part[next] is '*')
            {
                next++;
                (retry, taken) = (next, index);
            }
            else if (Take(part[next..], name[index]) is > 0 and var length)
            {
                next += length;
                index++;
            }
            else if (retry >= 0)
            {
                index = ++taken;
                next = retry;
            }
            else
            {
                return false;
            }
        }

        return part[next..].Trim('*').IsEmpty;
    }

    /// <summary>Compares one character with the start of a component.</summary>
    /// <param name="part">Rest of the component.</param>
    /// <param name="character">Character of the name.</param>
    /// <returns>Length of the matching sign, or 0.</returns>
    private static int Take(ReadOnlySpan<char> part, char character)
    {
        if (part.IsEmpty)
        {
            return 0;
        }

        if (part[0] is not '[')
        {
            return part[0] is '?' || part[0] == character ? 1 : 0;
        }

        var start = part is [_, '!', ..] ? LiteralLength - 1 : 1;
        var end = start < part.Length ? part[(start + 1)..].IndexOf(']') : -1;
        if (end < 0)
        {
            // A bracket that is not closed is an ordinary character.
            return character is '[' ? 1 : 0;
        }

        end += start + 1;
        return Contains(part[start..end], character) == (start == 1) ? end + 1 : 0;
    }

    /// <summary>Looks for a character in a set such as <c>a-z_</c>.</summary>
    /// <param name="set">Characters and ranges.</param>
    /// <param name="character">Character.</param>
    /// <returns>Whether the set has it.</returns>
    private static bool Contains(ReadOnlySpan<char> set, char character)
    {
        while (!set.IsEmpty)
        {
            var isRange = set is [_, '-', _, ..];
            if (character >= set[0] && character <= set[isRange ? LiteralLength - 1 : 0])
            {
                return true;
            }

            set = set[(isRange ? LiteralLength : 1)..];
        }

        return false;
    }
}
