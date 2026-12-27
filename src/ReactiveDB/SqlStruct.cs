// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.ObjectModel;
using System.Globalization;

namespace ReactiveDB;

/// <summary>Constructs and reads ordered SQL struct values.</summary>
internal static class SqlStruct
{
    /// <summary>Validates a field identifier.</summary>
    /// <param name="name">Identifier.</param>
    /// <returns>Validated name.</returns>
    /// <exception cref="FormatException">Invalid name.</exception>
    internal static string Name(string name)
    {
        if (SqlQuotedNames.IsEncoded(name))
        {
            return SqlQuotedNames.Decode(name);
        }

        if (name.Length == 0 || !(char.IsLetter(name[0]) || name[0] == '_'))
        {
            throw new FormatException("Expected a struct field name.");
        }

        foreach (var character in name)
        {
            if (!(char.IsLetterOrDigit(character) || character == '_'))
            {
                throw new FormatException("Invalid struct field name.");
            }
        }

        return name;
    }

    /// <summary>Creates a detached read-only struct.</summary>
    /// <typeparam name="T">Row.</typeparam>
    /// <param name="names">Field names.</param>
    /// <param name="readers">Field readers.</param>
    /// <param name="row">Input row.</param>
    /// <returns>Struct.</returns>
    internal static ReadOnlyDictionary<string, object?> Pack<T>(List<string> names, List<Func<T, object?>> readers, T row)
    {
        var values = new Dictionary<string, object?>(names.Count, StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < names.Count; i++)
        {
            values.Add(names[i], readers[i](row));
        }

        return new SqlStructValue(values);
    }

    /// <summary>Binds extraction functions or returns null for other names.</summary>
    /// <typeparam name="T">Row.</typeparam>
    /// <param name="name">Function.</param>
    /// <param name="args">Readers.</param>
    /// <returns>Reader.</returns>
    /// <exception cref="FormatException">Invalid arity.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (name is not ("STRUCT_EXTRACT" or "STRUCT_EXTRACT_AT"))
        {
            return SqlStructRemap.Bind(name, args) ?? SqlStructOperations.Bind(name, args) ?? SqlUnion.Bind(name, args)
                ?? SqlJsonWrite.Bind(name, args) ?? SqlJsonInspect.Bind(name, args) ?? SqlStructEdit.Bind(name, args);
        }

        if (args.Count != 2)
        {
            throw new FormatException("Struct extraction requires two arguments.");
        }

        return name == "STRUCT_EXTRACT"
            ? row => Extract(args[0](row), args[1](row))
            : row => At(args[0](row), args[1](row));
    }

    /// <summary>Reads a bracket field or list index.</summary>
    /// <param name="source">Container.</param>
    /// <param name="key">Name or position.</param>
    /// <returns>Value.</returns>
    internal static object? Index(object? source, object? key)
    {
        if (source is SqlTuple tuple)
        {
            return tuple.At(key);
        }

        return source is IReadOnlyDictionary<string, object?> ? Extract(source, key) : SqlList.Index(source, key);
    }

    /// <summary>Extracts a field by case-insensitive name.</summary>
    /// <param name="source">Struct.</param>
    /// <param name="key">Field.</param>
    /// <returns>Value or null for null operands.</returns>
    /// <exception cref="FormatException">Invalid operand or missing field.</exception>
    internal static object? Extract(object? source, object? key)
    {
        if (source is SqlTuple tuple)
        {
            return tuple.At(key);
        }

        if (source is null || key is null)
        {
            return null;
        }

        var fields = Fields(source);
        if (key is not string name)
        {
            throw new FormatException("Struct field name must be text.");
        }

        foreach (var field in fields)
        {
            if (string.Equals(field.Key, name, StringComparison.OrdinalIgnoreCase))
            {
                return field.Value;
            }
        }

        throw new FormatException($"Unknown struct field '{name}'.");
    }

    /// <summary>Extracts a field by one-based position.</summary>
    /// <param name="source">Struct.</param>
    /// <param name="position">Position.</param>
    /// <returns>Value or null for null operands.</returns>
    /// <exception cref="FormatException">Invalid position.</exception>
    internal static object? At(object? source, object? position)
    {
        if (source is SqlTuple tuple)
        {
            return tuple.At(position);
        }

        if (source is null || position is null)
        {
            return null;
        }

        var fields = Fields(source);
        var index = Convert.ToInt64(position, CultureInfo.InvariantCulture);
        if (index < 1 || index > fields.Count)
        {
            throw new FormatException("Struct position is out of range.");
        }

        using var values = fields.Values.GetEnumerator();
        while (index > 0)
        {
            _ = values.MoveNext();
            index--;
        }

        return values.Current;
    }

    /// <summary>Validates a struct operand.</summary>
    /// <param name="value">Operand.</param>
    /// <returns>Fields.</returns>
    /// <exception cref="FormatException">Not a struct.</exception>
    private static IReadOnlyDictionary<string, object?> Fields(object value) =>
        value as IReadOnlyDictionary<string, object?> ?? throw new FormatException("Expected a struct value.");
}
