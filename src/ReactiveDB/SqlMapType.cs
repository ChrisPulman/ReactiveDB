// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;

namespace ReactiveDB;

/// <summary>Binds recursive map declarations to immutable ordered values.</summary>
internal static class SqlMapType
{
    /// <summary>Number of map entry components.</summary>
    private const int PairWidth = 2;

    /// <summary>Recognizes a named map declaration.</summary>
    private static readonly Regex Prefix = new(@"\A\w+\s+(?<type>MAP)\s*\(", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking, TimeSpan.FromSeconds(1));

    /// <summary>Resolves a composite declaration.</summary>
    /// <param name="text">Declaration.</param>
    /// <param name="depth">Nesting depth.</param>
    /// <param name="align">Allow missing fields.</param>
    /// <returns>Composite converter or null.</returns>
    internal static Func<object, object?>? TakeComposite(ref string text, int depth, bool align) =>
        Take(ref text, depth, align) ?? SqlStructType.Take(ref text, depth, align) ?? SqlTaggedType.Take(ref text, depth, align);

    /// <summary>Extracts map types while retaining outer constraints.</summary>
    /// <param name="text">Column declaration.</param>
    /// <param name="depth">Enclosing nesting depth.</param>
    /// <param name="align">Whether child structures allow missing fields.</param>
    /// <returns>Converter, or null for another type.</returns>
    /// <exception cref="FormatException">Invalid map type or value.</exception>
    internal static Func<object, object?>? Take(ref string text, int depth, bool align)
    {
        var prefix = Prefix.Match(text);
        if (!prefix.Success)
        {
            return null;
        }

        if (depth >= SqlListType.MaximumDepth)
        {
            throw new FormatException("Composite type nesting exceeds the supported depth.");
        }

        var end = SqlNesting.Close(text, prefix.Length);
        var suffix = text.AsSpan(end + 1);
        var length = suffix.Length - suffix.TrimStart("[]0123456789 ".AsSpan()).Length;
        var childDepth = depth + 1 + suffix[..length].Count('[');
        var parts = SqlGrammar.Split(text[prefix.Length..end]);
        if (parts.Length != PairWidth)
        {
            throw new FormatException("MAP requires a key type and a value type.");
        }

        var key = Child(parts[0]);
        var value = Child(parts[1]);
        text = string.Concat(text.AsSpan(0, prefix.Groups["type"].Index), "VARCHAR", suffix);
        return Convert;

        SqlColumn Child(string type)
        {
            var checks = new List<string>();
            var references = new List<SqlReference>();
            var column = new SqlColumn($"entry {type}", checks, references, childDepth, align);
            if (column.Primary || column.Required || column.Unique || column.DefaultLiteral is not null || checks.Count != 0 || references.Count != 0)
            {
                throw new FormatException("Map children require unconstrained types.");
            }

            return column;
        }

        object? Convert(object input)
        {
            input = Decode(input);

            if (input is not SqlMap map)
            {
                throw SqlConversionPath.Shape("Expected a map.");
            }

            var keys = new object?[map.Count];
            var values = new object?[map.Count];
            for (var i = 0; i < map.Count; i++)
            {
                keys[i] = ConvertComponent(key, map[i].Key, i, true);
                values[i] = ConvertComponent(value, map[i].Value, i, false);
            }

            return SqlMap.FromConverted(keys, values);
        }
    }

    /// <summary>Converts an entry component and identifies failures by ordinal.</summary>
    /// <param name="column">Component type.</param>
    /// <param name="item">Source value.</param>
    /// <param name="index">Zero-based position.</param>
    /// <param name="key">Whether the component is a key.</param>
    /// <returns>Converted component.</returns>
    private static object? ConvertComponent(SqlColumn column, object? item, int index, bool key)
    {
        try
        {
            return column.ConvertValue(item);
        }
        catch (FormatException error)
        {
            throw SqlConversionPath.Entry(index, key, error);
        }
    }

    /// <summary>Decodes a stored map envelope.</summary>
    /// <param name="input">Stored value.</param>
    /// <returns>Decoded map or original value.</returns>
    /// <exception cref="FormatException">Invalid entry.</exception>
    private static object Decode(object input)
    {
        if (input is KeyValuePair<object, object?>[] map)
        {
            return SqlMap.Create(Array.ConvertAll(map, static pair => (object?)pair.Key), Array.ConvertAll(map, static pair => pair.Value))!;
        }

        if (input is IReadOnlyDictionary<string, object?> envelope && envelope.Count == 1 && envelope.TryGetValue("$map", out var entries) && entries is object?[] pairs)
        {
            var rawKeys = new object?[pairs.Length];
            var rawValues = new object?[pairs.Length];
            for (var i = 0; i < pairs.Length; i++)
            {
                if (pairs[i] is not object?[] { Length: PairWidth } pair)
                {
                    throw SqlConversionPath.Index(i, SqlConversionPath.Shape("Invalid stored map entry."));
                }

                rawKeys[i] = pair[0];
                rawValues[i] = pair[1];
            }

            input = SqlMap.Create(rawKeys, rawValues)!;
        }

        return input;
    }
}
