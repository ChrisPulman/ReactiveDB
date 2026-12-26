// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Aligns the named fields of two struct declarations at bind time.</summary>
internal static class SqlSetStruct
{
    /// <summary>Recognizes struct declarations, including collections of structs.</summary>
    /// <param name="type">Validated declaration.</param>
    /// <returns>Whether the leaf type is a struct.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool IsStruct(string type) => type.StartsWith("STRUCT", StringComparison.OrdinalIgnoreCase);

    /// <summary>Recognizes tagged union declarations, including collections of unions.</summary>
    /// <param name="type">Validated declaration.</param>
    /// <returns>Whether the leaf type is a tagged union.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool IsUnion(string type) => type.StartsWith("UNION", StringComparison.OrdinalIgnoreCase);

    /// <summary>Appends new names after the left fields and reconciles shared types recursively.</summary>
    /// <param name="left">First struct or tagged union declaration.</param>
    /// <param name="right">Second declaration of the same composite family.</param>
    /// <param name="merge">Rule for a field present in both declarations.</param>
    /// <returns>Combined declaration or null for incompatible field types.</returns>
    internal static string? Common(string left, string right, Func<string, string, string?> merge)
    {
        var fields = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var field in Fields(left))
        {
            fields.Add(field.Name, field.Type);
        }

        foreach (var field in Fields(right))
        {
            var type = field.Type;
            if (fields.TryGetValue(field.Name, out var previous))
            {
                var merged = merge(previous, type);
                if (merged is null)
                {
                    return null;
                }

                type = merged;
            }

            fields[field.Name] = type;
        }

        var declarations = new string[fields.Count];
        var index = 0;
        foreach (var field in fields)
        {
            declarations[index] = $"{field.Key} {field.Value}";
            index++;
        }

        var family = IsUnion(left) ? "UNION" : "STRUCT";
        return $"{family}({string.Join(", ", declarations)})";
    }

    /// <summary>Reads only top-level field separators, preserving nested declarations.</summary>
    /// <param name="declaration">Named struct type.</param>
    /// <returns>Ordered fields and their types.</returns>
    internal static IEnumerable<(string Name, string Type)> Fields(string declaration)
    {
        var start = declaration.IndexOf('(') + 1;
        foreach (var part in SqlGrammar.Split(declaration[start..^1]))
        {
            var split = part.AsSpan().IndexOfAny(" \t\r\n");
            yield return (part[..split], part[(split + 1)..].TrimStart());
        }
    }
}
