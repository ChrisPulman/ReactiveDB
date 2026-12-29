// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Combines maps and searches their entries.</summary>
internal static class SqlMapCombine
{
    /// <summary>Map combination function name.</summary>
    private const string MapConcat = "MAP_CONCAT";

    /// <summary>Binds map combination and membership.</summary>
    /// <typeparam name="T">Input row.</typeparam>
    /// <param name="name">Function name.</param>
    /// <param name="args">Argument readers.</param>
    /// <returns>Bound reader.</returns>
    /// <exception cref="FormatException">Invalid argument count.</exception>
    internal static Func<T, object?> Bind<T>(string name, List<Func<T, object?>> args)
    {
        const int entryArity = 3;
        const int binaryArity = 2;
        var count = name == "MAP_CONTAINS_ENTRY" ? entryArity : binaryArity;
        if (args.Count < count || (name != MapConcat && args.Count != count))
        {
            throw new FormatException("Invalid map function argument count.");
        }

        if (name != MapConcat)
        {
            return SqlDeclaredReader<T>.Bind(row => Contains(args, row, name == "MAP_CONTAINS_ENTRY"), "BOOLEAN");
        }

        var declaration = Declaration(args, out var changed);
        if (changed && declaration is not null)
        {
            var convert = SqlSetType.Converter(declaration);
            for (var index = 0; index < args.Count; index++)
            {
                var read = args[index];
                if (SqlTypeInspection.Declaration(read) != declaration)
                {
                    args[index] = new SqlCastReader<T>(read, convert, declaration, false).Read;
                }
            }
        }

        return SqlDeclaredReader<T>.Bind(row => Concat(args, row), declaration);
    }

    /// <summary>Finds a common map declaration when every non-null input is known.</summary>
    /// <typeparam name="T">Input row.</typeparam>
    /// <param name="args">Map readers.</param>
    /// <param name="changed">Whether typed inputs differ and require conversion.</param>
    /// <returns>Common declaration, or null when a result type cannot be determined safely.</returns>
    private static string? Declaration<T>(List<Func<T, object?>> args, out bool changed)
    {
        changed = false;
        string? result = null;
        foreach (var read in args)
        {
            if (read.Target is SqlLiteralReader<T> { Value: null })
            {
                continue;
            }

            var declaration = SqlTypeInspection.Declaration(read);
            if (declaration is null || !SqlSetMap.IsMap(declaration) || declaration.EndsWith(']'))
            {
                return null;
            }

            if (result is null)
            {
                result = declaration;
                continue;
            }

            changed |= !result.Equals(declaration, StringComparison.OrdinalIgnoreCase);
            result = SqlSetType.Common(result, declaration);
            if (result is null)
            {
                return null;
            }
        }

        return result;
    }

    /// <summary>Merges maps in argument order.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="args">Readers.</param>
    /// <param name="row">Input.</param>
    /// <returns>Merged map.</returns>
    private static SqlMap? Concat<T>(List<Func<T, object?>> args, T row)
    {
        var keys = new List<object?>();
        var values = new List<object?>();
        var positions = new Dictionary<object, int>(new SqlJoinKeys([], false));
        var any = false;
        foreach (var read in args)
        {
            if (read(row) is not { } source)
            {
                continue;
            }

            any = true;
            foreach (var entry in Require(source))
            {
                if (positions.TryGetValue(entry.Key, out var index))
                {
                    values[index] = entry.Value;
                }
                else
                {
                    positions.Add(entry.Key, keys.Count);
                    keys.Add(entry.Key);
                    values.Add(entry.Value);
                }
            }
        }

        return any ? SqlMap.Create(keys, values) : null;
    }

    /// <summary>Searches using SQL structural equality.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="args">Readers.</param>
    /// <param name="row">Input.</param>
    /// <param name="entry">Search keys and values.</param>
    /// <returns>Membership result.</returns>
    private static bool? Contains<T>(List<Func<T, object?>> args, T row, bool entry)
    {
        var source = args[0](row);
        var probe = args[1](row);
        if (source is null)
        {
            return null;
        }

        if (probe is null)
        {
            return entry ? false : null;
        }

        var map = Require(source);
        if (entry)
        {
            var value = args[2](row);
            var position = SqlMap.Position(map, probe);
            return position >= 0 && SqlJoinKeys.Equal(map[position].Value, value);
        }

        foreach (var pair in map)
        {
            if (SqlJoinKeys.Equal(pair.Value, probe))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Validates map operands.</summary>
    /// <param name="value">Operand.</param>
    /// <returns>Validated map.</returns>
    /// <exception cref="FormatException">Not a map.</exception>
    private static SqlMap Require(object value) => value as SqlMap ?? throw new FormatException("Expected a map.");
}
