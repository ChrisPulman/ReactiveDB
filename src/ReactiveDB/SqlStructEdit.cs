// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.ObjectModel;

namespace ReactiveDB;

/// <summary>Copies struct fields for updates, insertions and concatenation.</summary>
internal static class SqlStructEdit
{
    /// <summary>Recognizes named field functions.</summary>
    /// <param name="name">Function.</param>
    /// <returns>Whether named arguments are required.</returns>
    internal static bool Named(string name) => name.ToUpperInvariant() is "STRUCT_PACK" or "STRUCT_UPDATE" or "STRUCT_INSERT";

    /// <summary>Binds variadic struct concatenation.</summary>
    /// <typeparam name="T">Row.</typeparam>
    /// <param name="name">Function.</param>
    /// <param name="args">Readers.</param>
    /// <returns>Reader or null for unrelated functions.</returns>
    /// <exception cref="FormatException">No operands.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (name != "STRUCT_CONCAT")
        {
            return null;
        }

        if (args.Count == 0)
        {
            throw new FormatException("Struct concatenation requires at least one operand.");
        }

        return row => Concat(args, row);
    }

    /// <summary>Copies the source and applies a named field patch.</summary>
    /// <typeparam name="T">Row.</typeparam>
    /// <param name="source">Original struct.</param>
    /// <param name="names">Patch names.</param>
    /// <param name="readers">Patch readers.</param>
    /// <param name="row">Input.</param>
    /// <param name="insert">Reject replacing existing fields.</param>
    /// <returns>Read-only copy.</returns>
    internal static ReadOnlyDictionary<string, object?> Update<T>(object? source, List<string> names, List<Func<T, object?>> readers, T row, bool insert)
    {
        var values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        Merge(values, Fields(source), false);
        Merge(values, SqlStruct.Pack(names, readers, row), !insert);
        return new(values);
    }

    /// <summary>Appends every operand's fields in written order.</summary>
    /// <typeparam name="T">Row.</typeparam>
    /// <param name="args">Readers.</param>
    /// <param name="row">Input.</param>
    /// <returns>Read-only concatenation.</returns>
    private static ReadOnlyDictionary<string, object?> Concat<T>(List<Func<T, object?>> args, T row)
    {
        var values = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach (var read in args)
        {
            Merge(values, Fields(read(row)), false);
        }

        return new(values);
    }

    /// <summary>Copies fields while checking duplicate names.</summary>
    /// <param name="target">Destination.</param>
    /// <param name="source">Fields.</param>
    /// <param name="overwrite">Allow existing fields.</param>
    /// <exception cref="FormatException">Duplicate field.</exception>
    private static void Merge(Dictionary<string, object?> target, IReadOnlyDictionary<string, object?> source, bool overwrite)
    {
        foreach (var field in source)
        {
            if (!overwrite && target.ContainsKey(field.Key))
            {
                throw new FormatException($"Duplicate struct field '{field.Key}'.");
            }

            target[field.Key] = field.Value;
        }
    }

    /// <summary>Validates an untyped operand.</summary>
    /// <param name="value">Operand.</param>
    /// <returns>Struct fields.</returns>
    /// <exception cref="FormatException">Operand is not a struct.</exception>
    private static IReadOnlyDictionary<string, object?> Fields(object? value) =>
        value as IReadOnlyDictionary<string, object?> ?? throw new FormatException("Expected a struct operand.");
}
