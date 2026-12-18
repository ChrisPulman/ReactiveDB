// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;

namespace ReactiveDB;

/// <summary>Remaps records according to an explicit target declaration.</summary>
internal static class SqlStructRemap
{
    /// <summary>Required argument count.</summary>
    private const int Arity = 4;

    /// <summary>Binds a remapping function.</summary>
    /// <typeparam name="T">Input row.</typeparam>
    /// <param name="name">Function name.</param>
    /// <param name="args">Argument readers.</param>
    /// <returns>Bound reader or null.</returns>
    /// <exception cref="FormatException">Invalid target or arity.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (name != "REMAP_STRUCT")
        {
            return null;
        }

        if (args.Count != Arity)
        {
            throw new FormatException("remap_struct requires four arguments.");
        }

        var declaration = SqlCastReader<T>.TypeOf(args[1].Target)
            ?? throw new FormatException("remap_struct requires a declared target type.");
        var converter = new SqlColumn($"result {declaration}", [], []);
        object? Read(T row) => converter.ConvertValue(Remap(args[0](row), declaration, args[2](row), Fields(args[3](row))));
        return converter.Structure is { } structure ? structure.Bind<T>(Read) : SqlDeclaredReader<T>.Bind(Read, declaration);
    }

    /// <summary>Applies renames and defaults recursively while retaining existing null values.</summary>
    /// <param name="source">Source value.</param>
    /// <param name="type">Target declaration.</param>
    /// <param name="mapping">Explicit target to source names.</param>
    /// <param name="defaults">Missing field values.</param>
    /// <returns>Remapped value.</returns>
    /// <exception cref="FormatException">An invalid mapping or missing field.</exception>
    private static object? Remap(object? source, string type, object? mapping, object? defaults)
    {
        var map = Fields(mapping);
        var fallback = defaults is IReadOnlyDictionary<string, object?> ? Fields(defaults) : Fields(null);
        if (source is null)
        {
            return null;
        }

        if (type.EndsWith(']'))
        {
            return RemapList(source, type, map, fallback);
        }

        if (!type.StartsWith("STRUCT(", StringComparison.OrdinalIgnoreCase))
        {
            if (map.Count != 0 || fallback.Count != 0)
            {
                throw new FormatException("Scalar children cannot have field mappings.");
            }

            return source;
        }

        var columns = Columns(type, map, fallback);
        var input = Fields(source);
        var result = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
        foreach (var column in columns)
        {
            var (sourceName, children) = Mapping(column.Name, map);
            if (input.TryGetValue(sourceName, out var value))
            {
                result.Add(column.Name, column.ConvertValue(Remap(value, column.TypeName, children, fallback.GetValueOrDefault(column.Name))));
            }
            else if (fallback.TryGetValue(column.Name, out var defaultValue))
            {
                result.Add(column.Name, column.ConvertValue(defaultValue));
            }
            else
            {
                throw new FormatException("No source or default for target field.");
            }
        }

        return new SqlStructValue(result);
    }

    /// <summary>Resolves a field rename.</summary>
    /// <param name="name">Target name.</param>
    /// <param name="map">Mapping fields.</param>
    /// <returns>Source name and nested mapping.</returns>
    /// <exception cref="FormatException">Invalid mapping value.</exception>
    private static (string Name, object? Children) Mapping(string name, Dictionary<string, object?> map) =>
        !map.TryGetValue(name, out var rename) ? (name, null) : rename switch
        {
            string text => (text, null),
            SqlTuple tuple when tuple.Count == 2 && tuple[0] is string nested => (nested, tuple[1]),
            _ => throw new FormatException("Mapping values must name a source field."),
        };

    /// <summary>Validates target names.</summary>
    /// <param name="type">Target declaration.</param>
    /// <param name="map">Mappings.</param>
    /// <param name="fallback">Defaults.</param>
    /// <returns>Declared columns.</returns>
    /// <exception cref="FormatException">Unknown or duplicate name.</exception>
    private static List<SqlColumn> Columns(string type, Dictionary<string, object?> map, Dictionary<string, object?> fallback)
    {
        var columns = new List<SqlColumn>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var field in SqlGrammar.Split(type[(type.IndexOf('(') + 1)..^1]))
        {
            var column = new SqlColumn(field, [], []);
            _ = names.Add(column.Name);

            columns.Add(column);
        }

        ValidateNames(map, names);
        ValidateNames(fallback, names);
        return columns;
    }

    /// <summary>Rejects unknown field names.</summary>
    /// <param name="fields">Provided fields.</param>
    /// <param name="names">Allowed names.</param>
    /// <exception cref="FormatException">Unknown target.</exception>
    private static void ValidateNames(Dictionary<string, object?> fields, HashSet<string> names)
    {
        foreach (var key in fields.Keys)
        {
            if (!names.Contains(key))
            {
                throw new FormatException("Unknown target field.");
            }
        }
    }

    /// <summary>Remaps list children.</summary>
    /// <param name="source">Source list.</param>
    /// <param name="type">Target declaration.</param>
    /// <param name="map">Mappings.</param>
    /// <param name="fallback">Defaults.</param>
    /// <returns>Remapped list.</returns>
    /// <exception cref="FormatException">Invalid list.</exception>
    private static object?[] RemapList(object source, string type, Dictionary<string, object?> map, Dictionary<string, object?> fallback)
    {
#if NET11_0_OR_GREATER
        ValidateNames(map, [with(StringComparer.OrdinalIgnoreCase), "list"]);
#else
        ValidateNames(map, new(StringComparer.OrdinalIgnoreCase) { "list" });
#endif
        if (source is not IEnumerable list || source is string)
        {
            throw new FormatException("Invalid list remapping.");
        }

        var start = type.LastIndexOf('[');
        var values = new List<object?>();
        foreach (var item in list)
        {
            values.Add(Remap(item, type[..start], map.GetValueOrDefault("list"), fallback.GetValueOrDefault("list")));
        }

        return values.ToArray();
    }

    /// <summary>Reads a case insensitive mapping record.</summary>
    /// <param name="value">Record or null.</param>
    /// <returns>Detached fields.</returns>
    /// <exception cref="FormatException">Invalid record.</exception>
    private static Dictionary<string, object?> Fields(object? value) => value switch
    {
        null => Empty(),
        IReadOnlyDictionary<string, object?> fields => new(fields, StringComparer.OrdinalIgnoreCase),
        _ => throw new FormatException("Expected a struct mapping or defaults value."),
    };

    /// <summary>Creates an empty mapping.</summary>
    /// <returns>Empty mapping.</returns>
    private static Dictionary<string, object?> Empty()
    {
#if NET11_0_OR_GREATER
        return [with(StringComparer.OrdinalIgnoreCase)];
#else
        return new(StringComparer.OrdinalIgnoreCase);
#endif
    }
}
