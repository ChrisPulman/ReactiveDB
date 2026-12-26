// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.Json;

namespace ReactiveDB;

/// <summary>Expands JSON array and object wildcard selections.</summary>
internal static class SqlJsonWildcard
{
    /// <summary>Finds wildcard results, or null for a scalar path.</summary>
    /// <param name="root">Document root.</param>
    /// <param name="path">Selection path.</param>
    /// <returns>Ordered matches or null for a scalar selection.</returns>
    internal static List<JsonElement>? Resolve(JsonElement root, string path)
    {
        var (offset, array) = Find(path);
        if (offset < 0)
        {
            return null;
        }

        var selected = SqlJsonInspect.ResolvePath(root, path[..offset]);
        var results = new List<JsonElement>();
        if (selected is not null)
        {
            Expand(selected.Value, path[(offset + (array ? "[*]".Length : ".*".Length))..], array, results);
        }

        return results;
    }

    /// <summary>Infers the rank of a constant path selection without parsing a dummy document.</summary>
    /// <typeparam name="T">Source row type.</typeparam>
    /// <param name="path">Path reader.</param>
    /// <param name="element">Result for one match.</param>
    /// <returns>Static declaration, with VARIANT for each part whose shape depends on the path.</returns>
    internal static string Declaration<T>(Func<T, object?> path, string element)
    {
        if (path.Target is SqlLiteralReader<T> literal)
        {
            return literal.Value is string text && Find(text).Offset >= 0 ? $"{element}[]" : element;
        }

        if (path.Target is not SqlDeclaredReader<T> { Constant: System.Collections.IList paths })
        {
            var type = SqlTypeInspection.Declaration(path);
            return type is null or SqlVariantTypes.Declaration ? SqlVariantTypes.Declaration : Varying(element, type.EndsWith(']'));
        }

        return ListDeclaration(paths, element);
    }

    /// <summary>Infers the rank of a constant list of paths.</summary>
    /// <param name="paths">Constant selections.</param>
    /// <param name="element">Result for one match.</param>
    /// <returns>List declaration.</returns>
    private static string ListDeclaration(System.Collections.IList paths, string element)
    {
        bool? wildcard = null;
        foreach (var item in paths)
        {
            if (item is not string selection)
            {
                continue;
            }

            var multiple = Find(selection).Offset >= 0;
            if (wildcard.HasValue && wildcard.Value != multiple)
            {
                return Varying(element, true);
            }

            wildcard = multiple;
        }

        return wildcard == true ? $"{element}[][]" : $"{element}[]";
    }

    /// <summary>Keeps the dimensions shared by one match and a list of matches.</summary>
    /// <param name="element">Result for one match.</param>
    /// <param name="list">Whether the path is a list of selections.</param>
    /// <returns>Variant declaration with the known dimensions.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Varying(string element, bool list) =>
        string.Concat(SqlVariantTypes.Declaration, element.EndsWith(']') ? "[]" : string.Empty, list ? "[]" : string.Empty);

    /// <summary>Finds the first unquoted wildcard.</summary>
    /// <param name="path">Selection path.</param>
    /// <returns>Offset and wildcard kind.</returns>
    private static (int Offset, bool Array) Find(string path)
    {
        if (path.StartsWith('/'))
        {
            return (-1, false);
        }

        var quoted = false;
        for (var offset = 0; offset < path.Length; offset++)
        {
            if (quoted && path[offset] == '\\')
            {
                offset++;
                continue;
            }

            if (path[offset] == '"')
            {
                quoted = !quoted;
            }

            if (quoted)
            {
                continue;
            }

            if (path.AsSpan(offset).StartsWith("[*]", StringComparison.Ordinal))
            {
                return (offset, true);
            }

            if (path.AsSpan(offset).StartsWith(".*", StringComparison.Ordinal))
            {
                return (offset, false);
            }
        }

        return (-1, false);
    }

    /// <summary>Expands one wildcard container.</summary>
    /// <param name="selected">Container.</param>
    /// <param name="suffix">Remaining path.</param>
    /// <param name="array">Whether selecting array elements.</param>
    /// <param name="results">Output matches.</param>
    private static void Expand(JsonElement selected, string suffix, bool array, List<JsonElement> results)
    {
        if (array && selected.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in selected.EnumerateArray())
            {
                Append(item, suffix, results);
            }
        }
        else if (!array && selected.ValueKind == JsonValueKind.Object)
        {
            foreach (var item in selected.EnumerateObject())
            {
                Append(item.Value, suffix, results);
            }
        }
    }

    /// <summary>Adds matching descendants while retaining document order.</summary>
    /// <param name="root">Current match.</param>
    /// <param name="suffix">Remaining path.</param>
    /// <param name="results">Output matches.</param>
    private static void Append(JsonElement root, string suffix, List<JsonElement> results)
    {
        var nested = Resolve(root, suffix);
        if (nested is not null)
        {
            results.AddRange(nested);
            return;
        }

        var selected = SqlJsonInspect.ResolvePath(root, suffix);
        if (selected is not null)
        {
            results.Add(selected.Value);
        }
    }
}
