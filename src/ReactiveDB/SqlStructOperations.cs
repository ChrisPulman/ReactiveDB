// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Ordered struct inspection functions.</summary>
internal static class SqlStructOperations
{
    /// <summary>Function name.</summary>
    private const string ContainsFunction = "STRUCT_CONTAINS";

    /// <summary>Function name.</summary>
    private const string ValuesFunction = "STRUCT_VALUES";

    /// <summary>Function name.</summary>
    private const string KeysFunction = "STRUCT_KEYS";

    /// <summary>Binary argument count.</summary>
    private const int BinaryArity = 2;

    /// <summary>Binds struct inspection.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="name">Function name.</param>
    /// <param name="args">Arguments.</param>
    /// <returns>Bound reader or null.</returns>
    /// <exception cref="FormatException">Invalid arguments.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (name is not (KeysFunction or ValuesFunction or ContainsFunction or "STRUCT_POSITION" or "STRUCT_INDEXOF"))
        {
            return null;
        }

        var unary = name is KeysFunction or ValuesFunction;
        if (args.Count != (unary ? 1 : BinaryArity))
        {
            throw new FormatException("Invalid struct inspection argument count.");
        }

        return row => Inspect(name, args[0](row), unary ? null : args[1](row));
    }

    /// <summary>Inspects ordered typed fields.</summary>
    /// <param name="name">Operation.</param>
    /// <param name="source">Struct or tuple.</param>
    /// <param name="probe">Search value.</param>
    /// <returns>Inspection result.</returns>
    /// <exception cref="FormatException">Invalid container.</exception>
    private static object? Inspect(string name, object? source, object? probe)
    {
        if (source is null)
        {
            return null;
        }

        Validate(source);

        if (name == KeysFunction)
        {
            return Read(source, true);
        }

        if (name == ValuesFunction)
        {
            return new SqlTuple(Read(source, false));
        }

        if (name == ContainsFunction && probe is null)
        {
            return null;
        }

        var position = Find(source, probe);
        if (position.HasValue)
        {
            return name == ContainsFunction ? true : (object)position.Value;
        }

        return name == ContainsFunction ? false : null;
    }

    /// <summary>Copies ordered entries.</summary>
    /// <param name="source">Container.</param>
    /// <param name="keys">Whether to read keys.</param>
    /// <returns>Entries.</returns>
    /// <exception cref="FormatException">Invalid container.</exception>
    private static object?[] Read(object source, bool keys)
    {
        object?[] result;
        if (source is IReadOnlyDictionary<string, object?> fields)
        {
            result = new object?[fields.Count];
            var index = 0;
            foreach (var pair in fields)
            {
                result[index] = keys ? pair.Key : pair.Value;
                index++;
            }
        }
        else if (source is SqlTuple tuple && !keys)
        {
            result = new object?[tuple.Count];
            for (var index = 0; index < tuple.Count; index++)
            {
                result[index] = tuple[index];
            }
        }
        else
        {
            throw new FormatException("Expected a compatible struct or tuple.");
        }

        return result;
    }

    /// <summary>Finds the first matching entry without copying fields.</summary>
    /// <param name="source">Validated container.</param>
    /// <param name="probe">Search value.</param>
    /// <returns>One-based position or null.</returns>
    private static int? Find(object source, object? probe)
    {
        if (source is IReadOnlyDictionary<string, object?> fields)
        {
            var position = 0;
            foreach (var pair in fields)
            {
                position++;
                if (SqlJoinKeys.Equal(pair.Value, probe))
                {
                    return position;
                }
            }
        }
        else
        {
            var tuple = (SqlTuple)source;
            for (var index = 0; index < tuple.Count; index++)
            {
                if (SqlJoinKeys.Equal(tuple[index], probe))
                {
                    return index + 1;
                }
            }
        }

        return null;
    }

    /// <summary>Validates the container before null search handling.</summary>
    /// <param name="source">Container.</param>
    /// <exception cref="FormatException">Invalid container.</exception>
    private static void Validate(object source)
    {
        if (source is not (IReadOnlyDictionary<string, object?> or SqlTuple))
        {
            throw new FormatException("Expected a compatible struct or tuple.");
        }
    }
}
