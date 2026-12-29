// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Collections.Frozen;
using System.Collections.ObjectModel;

namespace ReactiveDB;

/// <summary>Immutable ordered map with SQL key equality.</summary>
/// <param name="keys">Ordered keys.</param>
/// <param name="values">Ordered values.</param>
/// <param name="positions">Owned key index, omitted for a single entry.</param>
internal sealed class SqlMap(ReadOnlyCollection<object?> keys, ReadOnlyCollection<object?> values, Dictionary<object, int>? positions) : IReadOnlyList<KeyValuePair<object, object?>>
{
    /// <summary>SQL scalar key comparer.</summary>
    private static readonly SqlJoinKeys Comparer = new([], false);

    /// <summary>Binary map functions.</summary>
    private static readonly FrozenDictionary<string, Func<object?, object?, object?>> Binary = new Dictionary<string, Func<object?, object?, object?>>(StringComparer.Ordinal)
    {
        ["MAP"] = Create,
        ["MAP_EXTRACT_VALUE"] = Lookup,
        ["MAP_EXTRACT"] = Extract,
        ["ELEMENT_AT"] = Extract,
        ["MAP_CONTAINS"] = static (map, key) => map is null || key is null ? null : SqlComparison.Box(Position(Require(map), key) >= 0),
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>Shared empty map.</summary>
    private static readonly SqlMap Empty = new(Array.AsReadOnly(Array.Empty<object?>()), Array.AsReadOnly(Array.Empty<object?>()), []);

    /// <summary>Gets the entry count.</summary>
    public int Count => OrderedKeys.Count;

    /// <summary>Gets detached ordered keys.</summary>
    private ReadOnlyCollection<object?> OrderedKeys { get; } = keys;

    /// <summary>Gets detached ordered values.</summary>
    private ReadOnlyCollection<object?> OrderedValues { get; } = values;

    /// <summary>Gets key positions, or null for a single entry.</summary>
    private Dictionary<object, int>? Positions { get; } = positions;

    /// <summary>Gets an entry in insertion order.</summary>
    /// <param name="index">Zero-based position.</param>
    /// <returns>Key and value.</returns>
    public KeyValuePair<object, object?> this[int index] => new(OrderedKeys[index]!, OrderedValues[index]);

    /// <inheritdoc/>
    public override bool Equals(object? obj) =>
        obj is SqlMap other && SqlJoinKeys.Equal(OrderedKeys, other.OrderedKeys) && SqlJoinKeys.Equal(OrderedValues, other.OrderedValues);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(SqlJoinKeys.Hash(OrderedKeys), SqlJoinKeys.Hash(OrderedValues));

    /// <summary>Enumerates entries in insertion order.</summary>
    /// <returns>Enumerator.</returns>
    public IEnumerator<KeyValuePair<object, object?>> GetEnumerator()
    {
        for (var i = 0; i < Count; i++)
        {
            yield return this[i];
        }
    }

    /// <summary>Enumerates entries.</summary>
    /// <returns>Enumerator.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>Binds map operations.</summary>
    /// <typeparam name="T">Row.</typeparam>
    /// <param name="name">Function.</param>
    /// <param name="args">Readers.</param>
    /// <returns>Reader or null.</returns>
    /// <exception cref="FormatException">Invalid operands.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        switch (name)
        {
            case "SWITCH":
                return BindSwitch(args);
            case "JSON_DEEP_MERGE":
                return SqlJsonDelta.Bind(args, false);
            case "JSON_MERGE_PATCH_DIFF":
                return SqlJsonDelta.Bind(args, true);
            case "JSON_MERGE_PATCH":
                return SqlJsonMergePatch.Bind(args);
            case "MAP_ENTRIES" or "MAP_FROM_ENTRIES":
                return BindEntries(name, args);
            case "JSON_KEYS":
                return SqlJsonKeys.Bind(args);
        }
        if (name == "MAP" && args.Count == 0)
        {
            return new SqlDeclaredReader<T>(static _ => Empty, "MAP(INTEGER, INTEGER)").Read;
        }

        if (Binary.TryGetValue(name, out var binary))
        {
            if (args.Count != 2)
            {
                throw new FormatException("Map operation requires two arguments.");
            }

            Func<T, object?> read = row => binary(args[0](row), args[1](row));
            return DeclareMap(name, args, read);
        }

        return BindUnary(name, args);
    }

    /// <summary>Routes bracket access according to the evaluated container type.</summary>
    /// <param name="source">Container value.</param>
    /// <param name="key">Key, position or field.</param>
    /// <returns>Element value.</returns>
    internal static object? Index(object? source, object? key) =>
        source is SqlMap ? Lookup(source, key) : SqlStruct.Index(source, key);

    /// <summary>Finds the type of a subscript on a map, record or list that is typed only as a projection.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="source">Subscripted value.</param>
    /// <param name="key">Subscript.</param>
    /// <returns>Element declaration or null.</returns>
    internal static string? IndexedType<T>(Func<T, object?> source, Func<T, object?> key)
    {
        var type = SqlStaticType.Of(source);
        if (MapTypes(type) is { } map)
        {
            return map.Value;
        }

        return key.Target is SqlLiteralReader<T> { Value: string name } ? SqlSetStruct.Field(type, name) : SqlStaticType.Element(type);
    }

    /// <summary>Reads a scalar map value.</summary>
    /// <param name="source">Map.</param>
    /// <param name="key">Key.</param>
    /// <returns>Value or null.</returns>
    internal static object? Lookup(object? source, object? key)
    {
        if (source is null || key is null)
        {
            return null;
        }

        var map = Require(source);
        var index = Position(map, key);
        return index < 0 ? null : map.OrderedValues[index];
    }

    /// <summary>Creates a map with detached ordered lists.</summary>
    /// <param name="keys">Keys list.</param>
    /// <param name="values">Values list.</param>
    /// <returns>Map or null.</returns>
    /// <exception cref="FormatException">Invalid keys or dimensions.</exception>
    internal static SqlMap? Create(object? keys, object? values)
    {
        if (keys is null || values is null)
        {
            return null;
        }

        var a = SqlList.List(keys);
        var b = SqlList.List(values);
        if (a.Count != b.Count)
        {
            throw new FormatException("Map key and value counts differ.");
        }

        return Populate(a, b, new object?[a.Count], new object?[a.Count], false);
    }

    /// <summary>Finds a key by SQL equality, and after conversion to the key type when it has another type.</summary>
    /// <param name="map">Map.</param>
    /// <param name="key">Key.</param>
    /// <returns>Index or minus one.</returns>
    internal static int Position(SqlMap map, object key)
    {
        var position = StoredPosition(map, key);
        return position >= 0 || map.Count == 0 || SqlMapKey.Convert(map.OrderedKeys[0]!, key) is not { } converted
            ? position
            : StoredPosition(map, converted);
    }

    /// <summary>Consumes private, equal-length arrays from a bound map conversion.</summary>
    /// <param name="keys">Converted keys whose ownership transfers to the map.</param>
    /// <param name="values">Converted values whose ownership transfers to the map.</param>
    /// <returns>The converted map.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static SqlMap FromConverted(object?[] keys, object?[] values) => Populate(keys, values, keys, values, true);

    /// <summary>Compares ordered key and value pairs lexicographically.</summary>
    /// <param name="other">Right operand.</param>
    /// <returns>Relative order.</returns>
    internal int Compare(SqlMap other)
    {
        var length = Math.Min(Count, other.Count);
        for (var i = 0; i < length; i++)
        {
            var order = SqlComparison.Compare(OrderedKeys[i], other.OrderedKeys[i]);
            if (order != 0)
            {
                return order;
            }

            order = SqlComparison.Compare(OrderedValues[i], other.OrderedValues[i]);
            if (order != 0)
            {
                return order;
            }
        }

        return Count.CompareTo(other.Count);
    }

    /// <summary>Detaches nested components and indexes maps with multiple entries.</summary>
    /// <param name="a">Source keys.</param>
    /// <param name="b">Source values.</param>
    /// <param name="k">Owned key buffer.</param>
    /// <param name="v">Owned value buffer.</param>
    /// <param name="conversion">Whether to include the entry path on error.</param>
    /// <returns>Immutable map.</returns>
    /// <exception cref="FormatException">A key is null or repeated.</exception>
    private static SqlMap Populate(IList a, IList b, object?[] k, object?[] v, bool conversion)
    {
        if (k.Length == 0)
        {
            return Empty;
        }

        var seen = k.Length == 1 ? null : new Dictionary<object, int>(k.Length, Comparer);
        for (var i = 0; i < k.Length; i++)
        {
            if (Snapshot(a[i], 0) is not { } key || (seen is not null && !seen.TryAdd(key, i)))
            {
                var error = new FormatException("Map keys must be non-null and unique.");
                throw conversion ? SqlConversionPath.Entry(i, true, error) : error;
            }

            k[i] = key;
            v[i] = Snapshot(b[i], 0);
        }

        return new(Array.AsReadOnly(k), Array.AsReadOnly(v), seen);
    }

    /// <summary>Binds a key-first map lookup with an optional missing-key default.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="args">Key, map and optional default readers.</param>
    /// <returns>Bound lookup.</returns>
    /// <exception cref="FormatException">Invalid argument count.</exception>
    private static Func<T, object?> BindSwitch<T>(List<Func<T, object?>> args)
    {
        const int binaryArity = 2;
        const int defaultArity = 3;
        if (args.Count is not (binaryArity or defaultArity))
        {
            throw new FormatException("Switch requires a key, map and optional default.");
        }

        Func<T, object?> read = row =>
        {
            var key = args[0](row);
            var source = args[1](row);
            if (key is null || source is null)
            {
                return null;
            }

            var map = Require(source);
            var position = Position(map, key);
            if (position >= 0)
            {
                return map.OrderedValues[position];
            }

            return args.Count == defaultArity ? args[binaryArity](row) : null;
        };

        var children = MapTypes(args[1]);
        var fallback = args.Count == defaultArity ? SqlTypeInspection.Declaration(args[binaryArity]) : null;
        return children is { } map && (args.Count == binaryArity || fallback == "NULL" || string.Equals(fallback, map.Value, StringComparison.OrdinalIgnoreCase))
            ? SqlDeclaredReader<T>.Bind(read, map.Value)
            : read;
    }

    /// <summary>Binds map entry conversions.</summary>
    /// <typeparam name="T">Row.</typeparam>
    /// <param name="name">Operation.</param>
    /// <param name="args">Readers.</param>
    /// <returns>Reader.</returns>
    /// <exception cref="FormatException">Invalid arity.</exception>
    private static Func<T, object?> BindEntries<T>(string name, List<Func<T, object?>> args)
    {
        if (args.Count != 1)
        {
            throw new FormatException("Map entry operation requires one argument.");
        }

        Func<T, object?> read = row => Entries(args[0](row), name);
        if (name == "MAP_ENTRIES")
        {
            var map = MapTypes(args[0]);
            return map is { } fields ? SqlDeclaredReader<T>.Bind(read, $"STRUCT(key {fields.Key}, value {fields.Value})[]") : read;
        }

        var declaration = SqlCollectionDeclaration.Element(args[0]);
        if (declaration is not null && declaration.StartsWith("STRUCT(", StringComparison.OrdinalIgnoreCase) && declaration.EndsWith(')'))
        {
            const int prefixLength = 7;
            const int suffixLength = 1;
            var fields = SqlGrammar.Split(declaration[prefixLength..^suffixLength]);
            if (fields.Length == 2)
            {
                var key = new SqlColumn(fields[0], [], []);
                var value = new SqlColumn(fields[1], [], []);
                return SqlDeclaredReader<T>.Bind(read, $"MAP({key.TypeName}, {value.TypeName})");
            }
        }

        return read;
    }

    /// <summary>Retains constructor child declarations.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="name">Operation.</param>
    /// <param name="args">Operands.</param>
    /// <param name="read">Bound operation.</param>
    /// <returns>Typed selector.</returns>
    private static Func<T, object?> DeclareMap<T>(string name, List<Func<T, object?>> args, Func<T, object?> read)
    {
        if (name == "MAP")
        {
            var key = SqlCollectionDeclaration.Element(args[0]);
            var value = SqlCollectionDeclaration.Element(args[1]);
            return key is not null && value is not null
                ? SqlDeclaredReader<T>.Bind(read, $"MAP({MapChild(key)}, {MapChild(value)})")
                : SqlStaticType.Attach(read, MapType(SqlStaticType.Element(SqlStaticType.Of(args[0])), SqlStaticType.Element(SqlStaticType.Of(args[1]))));
        }

        var children = MapTypes(args[0]);
        return children is { } map
            ? name switch
            {
                "MAP_EXTRACT_VALUE" => SqlDeclaredReader<T>.Bind(read, map.Value),
                "MAP_CONTAINS" => SqlDeclaredReader<T>.Bind(read, "BOOLEAN"),
                _ => SqlDeclaredReader<T>.Bind(read, $"{map.Value}[]"),
            }
            : read;
    }

    /// <summary>Reads the children of a scalar map declaration without evaluating the operand.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="read">Map operand.</param>
    /// <returns>Key and value declarations, or null if unknown or not a scalar map.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static (string Key, string Value)? MapTypes<T>(Func<T, object?> read) => MapTypes(SqlTypeInspection.Declaration(read));

    /// <summary>Splits a map declaration into its key and value types.</summary>
    /// <param name="declaration">Declaration or null.</param>
    /// <returns>Child declarations, or null for another type.</returns>
    private static (string Key, string Value)? MapTypes(string? declaration)
    {
        if (declaration is null || !declaration.StartsWith("MAP(", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        const int prefixLength = 4;
        var end = SqlNesting.Close(declaration, prefixLength);
        if (end != declaration.Length - 1)
        {
            return null;
        }

        var children = SqlGrammar.Split(declaration[prefixLength..end]);
        return (children[0].Trim(), children[1].Trim());
    }

    /// <summary>Describes a map with children that are typed only as projections.</summary>
    /// <param name="key">Key declaration.</param>
    /// <param name="value">Value declaration.</param>
    /// <returns>Map declaration or null.</returns>
    private static string? MapType(string? key, string? value) => key is null || value is null ? null : $"MAP({MapChild(key)}, {MapChild(value)})";

    /// <summary>Resolves untyped null map children.</summary>
    /// <param name="declaration">Child type.</param>
    /// <returns>Storable child type.</returns>
    private static string MapChild(string declaration) => declaration == "NULL" ? "INTEGER" : declaration;

    /// <summary>Binds map metadata.</summary>
    /// <typeparam name="T">Row.</typeparam>
    /// <param name="name">Operation.</param>
    /// <param name="args">Readers.</param>
    /// <returns>Reader or null.</returns>
    /// <exception cref="FormatException">Invalid arity.</exception>
    private static Func<T, object?>? BindUnary<T>(string name, List<Func<T, object?>> args)
    {
        if (name is not ("MAP_KEYS" or "MAP_VALUES" or "CARDINALITY"))
        {
            return null;
        }

        if (args.Count != 1)
        {
            throw new FormatException("Map operation requires one argument.");
        }

        Func<T, object?> read = row => args[0](row) is { } value ? Unary(Require(value), name) : null;
        var children = MapTypes(args[0]);
        return children is { } map
            ? SqlDeclaredReader<T>.Bind(read, name switch
            {
                "MAP_KEYS" => $"{map.Key}[]",
                "MAP_VALUES" => $"{map.Value}[]",
                _ => "BIGINT",
            })
            : read;
    }

    /// <summary>Converts between ordered maps and entry structs.</summary>
    /// <param name="value">Map or entry list.</param>
    /// <param name="name">Operation.</param>
    /// <returns>Converted value.</returns>
    /// <exception cref="FormatException">Invalid entries.</exception>
    private static object? Entries(object? value, string name)
    {
        if (value is null)
        {
            return null;
        }

        if (name == "MAP_ENTRIES")
        {
            var map = Require(value);
            var result = new object?[map.Count];
            for (var i = 0; i < map.Count; i++)
            {
                result[i] = new SqlStructValue(new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase)
                { ["key"] = map.OrderedKeys[i], ["value"] = map.OrderedValues[i] });
            }

            return Array.AsReadOnly(result);
        }

        const int pairSize = 2;
        var entries = SqlList.List(value);
        var entryKeys = new object?[entries.Count];
        var entryValues = new object?[entries.Count];
        for (var i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            var count = entry switch { SqlTuple tuple => tuple.Count, IReadOnlyDictionary<string, object?> fields => fields.Count, _ => -1 };
            if (count != pairSize)
            {
                throw new FormatException("Map entries require two-field structs.");
            }

            entryKeys[i] = SqlStruct.At(entry, 1L);
            entryValues[i] = SqlStruct.At(entry, pairSize);
        }

        return Create(entryKeys, entryValues);
    }

    /// <summary>Returns an empty or singleton value list.</summary>
    /// <param name="source">Map.</param>
    /// <param name="key">Key.</param>
    /// <returns>Extracted list.</returns>
    private static ReadOnlyCollection<object?>? Extract(object? source, object? key)
    {
        if (source is null)
        {
            return null;
        }

        var map = Require(source);
        var index = key is null ? -1 : Position(map, key);
        return index < 0 ? Array.AsReadOnly(Array.Empty<object?>()) : Array.AsReadOnly(new object?[] { map.OrderedValues[index] });
    }

    /// <summary>Finds a key by SQL equality.</summary>
    /// <param name="map">Map.</param>
    /// <param name="key">Key.</param>
    /// <returns>Index or minus one.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static int StoredPosition(SqlMap map, object key) =>
        map.Positions is { } positions ? positions.GetValueOrDefault(key, -1) : SingletonPosition(map, key);

    /// <summary>Locates a single key without building a hash index.</summary>
    /// <param name="map">Single-entry map.</param>
    /// <param name="key">Lookup key.</param>
    /// <returns>Zero for a match, otherwise minus one.</returns>
    private static int SingletonPosition(SqlMap map, object key) => SqlJoinKeys.Equal(map.OrderedKeys[0], key) ? 0 : -1;

    /// <summary>Detaches mutable nested lists and byte buffers from mapped inputs.</summary>
    /// <param name="value">Key or value.</param>
    /// <param name="depth">List depth.</param>
    /// <returns>Owned SQL value.</returns>
    private static object? Snapshot(object? value, int depth)
    {
        if (value is byte[] bytes)
        {
            return new Blob([.. bytes]);
        }

        if (value is not IList list)
        {
            return value;
        }

        SqlKeyComparer.CheckDepth(depth);
        var items = new object?[list.Count];
        for (var i = 0; i < items.Length; i++)
        {
            items[i] = Snapshot(list[i], depth + 1);
        }

        return Array.AsReadOnly(items);
    }

    /// <summary>Reads map metadata.</summary>
    /// <param name="map">Map.</param>
    /// <param name="name">Function.</param>
    /// <returns>Keys, values or count.</returns>
    private static object Unary(SqlMap map, string name) => name switch
    {
        "MAP_KEYS" => map.OrderedKeys,
        "MAP_VALUES" => map.OrderedValues,
        _ => (long)map.OrderedKeys.Count,
    };

    /// <summary>Validates a map value.</summary>
    /// <param name="value">Value.</param>
    /// <returns>Map.</returns>
    /// <exception cref="FormatException">Wrong kind.</exception>
    private static SqlMap Require(object value) => value as SqlMap ?? throw new FormatException("Expected a map.");
}
