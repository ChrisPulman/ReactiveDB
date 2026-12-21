// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB;

/// <summary>Selects frozen variant children without converting their types.</summary>
internal static class SqlVariantPath
{
    /// <summary>Malformed path message.</summary>
    private const string InvalidPath = "Invalid variant path.";

    /// <summary>Selects a path, using zero based array indices.</summary>
    /// <param name="value">Frozen root.</param>
    /// <param name="path">Key or inspection path.</param>
    /// <param name="found">Selected frozen value.</param>
    /// <returns>Whether the path exists.</returns>
    /// <exception cref="FormatException">The path is malformed.</exception>
    internal static bool TryGet(object? value, object path, out object? found)
    {
        var text = Convert.ToString(path, CultureInfo.InvariantCulture)!;
        found = value;
        if (text.Length == 0 || text == "$")
        {
            return true;
        }

        if (text[0] == '/')
        {
            foreach (var part in text[1..].Split('/'))
            {
                if (!Select(found, part.Replace("~1", "/", StringComparison.Ordinal).Replace("~0", "~", StringComparison.Ordinal), out found))
                {
                    return false;
                }
            }

            return true;
        }

        if (text[0] != '$')
        {
            return Select(found, text, out found);
        }

        var offset = 1;
        while (offset < text.Length)
        {
            var token = ReadToken(text, ref offset);
            if (!Select(found, token, out found))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Extracts a direct key or one based array position.</summary>
    /// <param name="value">Frozen root.</param>
    /// <param name="field">Key or integer position; negative positions count from the end.</param>
    /// <returns>The selected variant, or null for a missing child.</returns>
    /// <exception cref="FormatException">The array position is invalid.</exception>
    internal static Variant? Extract(object? value, object field)
    {
        if (field is string key)
        {
            return value is IReadOnlyDictionary<string, object?> map && map.TryGetValue(key, out var child) ? Variant.FromFrozen(child) : null;
        }

        var text = Convert.ToString(field, CultureInfo.InvariantCulture);
        if (!long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var position) || position == 0)
        {
            throw new FormatException("Variant array extraction requires a nonzero integer.");
        }

        if (value is not IReadOnlyList<object?> array)
        {
            return null;
        }

        var index = position < 0 ? array.Count + position : position - 1;
        return index >= 0 && index < array.Count ? Variant.FromFrozen(array[(int)index]) : null;
    }

    /// <summary>Reads the next member or index.</summary>
    /// <param name="text">Path text.</param>
    /// <param name="offset">Current position.</param>
    /// <returns>Decoded member or index.</returns>
    /// <exception cref="FormatException">The path is malformed.</exception>
    private static string ReadToken(string text, ref int offset)
    {
        if (text[offset] == '[')
        {
            offset++;
            return ReadBracket(text, ref offset);
        }

        if (text[offset] != '.')
        {
            throw new FormatException(InvalidPath);
        }

        offset++;
        var start = offset;
        while (offset < text.Length && text[offset] is not '.' and not '[')
        {
            offset++;
        }

        return offset > start ? text[start..offset] : throw new FormatException(InvalidPath);
    }

    /// <summary>Reads a bracket member while respecting JSON string escapes.</summary>
    /// <param name="text">Path text.</param>
    /// <param name="offset">Position following the opening bracket.</param>
    /// <returns>Decoded member or index.</returns>
    /// <exception cref="FormatException">The bracket expression is malformed.</exception>
    private static string ReadBracket(string text, ref int offset)
    {
        if (offset < text.Length && text[offset] == '"')
        {
            return ReadQuoted(text, ref offset);
        }

        var end = text.IndexOf(']', offset);
        if (end < 0)
        {
            throw new FormatException(InvalidPath);
        }

        var token = text[offset..end];
        if (!int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out _))
        {
            throw new FormatException(InvalidPath);
        }

        offset = end + 1;
        return token;
    }

    /// <summary>Reads a quoted member followed by its closing bracket.</summary>
    /// <param name="text">Path text.</param>
    /// <param name="offset">Opening quote position.</param>
    /// <returns>Decoded member.</returns>
    /// <exception cref="FormatException">The quoted member is malformed.</exception>
    private static string ReadQuoted(string text, ref int offset)
    {
        var start = offset;
        offset++;
        while (offset < text.Length)
        {
            var current = text[offset];
            offset++;
            if (current == '\\')
            {
                offset++;
                continue;
            }

            if (current == '"')
            {
                return FinishQuoted(text, start, ref offset);
            }
        }

        throw new FormatException(InvalidPath);
    }

    /// <summary>Decodes a completed quoted member.</summary>
    /// <param name="text">Path text.</param>
    /// <param name="start">Opening quote position.</param>
    /// <param name="offset">Position following the closing quote.</param>
    /// <returns>Decoded member.</returns>
    /// <exception cref="FormatException">The member or closing bracket is malformed.</exception>
    private static string FinishQuoted(string text, int start, ref int offset)
    {
        if (offset >= text.Length || text[offset] != ']')
        {
            throw new FormatException(InvalidPath);
        }

        var quoted = text[start..offset];
        offset++;
        try
        {
            using var document = System.Text.Json.JsonDocument.Parse(quoted);
            return document.RootElement.GetString()!;
        }
        catch (System.Text.Json.JsonException error)
        {
            throw new FormatException(InvalidPath, error);
        }
    }

    /// <summary>Selects one zero based child.</summary>
    /// <param name="value">Parent.</param>
    /// <param name="token">Key or index.</param>
    /// <param name="found">Child.</param>
    /// <returns>Whether the child exists.</returns>
    private static bool Select(object? value, string token, out object? found)
    {
        found = null;
        if (value is IReadOnlyDictionary<string, object?> map)
        {
            return map.TryGetValue(token, out found);
        }

        if (value is IReadOnlyList<object?> array && int.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out var index) && index < array.Count)
        {
            found = array[index];
            return true;
        }

        return false;
    }
}
