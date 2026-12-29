// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Collections.Frozen;
using System.Collections.ObjectModel;
using System.Globalization;

namespace ReactiveDB;

/// <summary>Binds list operations once per statement and returns read-only SQL lists.</summary>
internal static class SqlList
{
    /// <summary>Number of arguments in a binary function.</summary>
    private const int Pair = 2;

    /// <summary>Two-argument operations indexed by SQL function name.</summary>
    private static readonly FrozenDictionary<string, Func<object?, object?, object?>> Binary = new Dictionary<string, Func<object?, object?, object?>>(StringComparer.Ordinal)
    {
        ["ARRAY_CROSS_PRODUCT"] = SqlVector.Cross,
        ["LIST_NEGATIVE_DOT_PRODUCT"] = static (left, right) => SqlVector.Evaluate(left, right, static (a, b) => -SqlVector.Dot(a, b)),
        ["ARRAY_NEGATIVE_DOT_PRODUCT"] = static (left, right) => SqlVector.Evaluate(left, right, static (a, b) => -SqlVector.Dot(a, b)),
        ["LIST_DISTANCE"] = static (left, right) => SqlVector.Evaluate(left, right, SqlVector.Distance),
        ["LIST_COSINE_SIMILARITY"] = static (left, right) => SqlVector.Evaluate(left, right, SqlVector.Similarity),
        ["LIST_COSINE_DISTANCE"] = static (left, right) => SqlVector.Evaluate(left, right, static (a, b) => 1 - SqlVector.Similarity(a, b)),
        ["LIST_INNER_PRODUCT"] = static (left, right) => SqlVector.Evaluate(left, right, SqlVector.Dot),
        ["LIST_DOT_PRODUCT"] = static (left, right) => SqlVector.Evaluate(left, right, SqlVector.Dot),
        ["LIST_NEGATIVE_INNER_PRODUCT"] = static (left, right) => SqlVector.Evaluate(left, right, static (a, b) => -SqlVector.Dot(a, b)),
        ["ARRAY_DISTANCE"] = static (left, right) => SqlVector.Evaluate(left, right, SqlVector.Distance),
        ["ARRAY_COSINE_SIMILARITY"] = static (left, right) => SqlVector.Evaluate(left, right, SqlVector.Similarity),
        ["ARRAY_COSINE_DISTANCE"] = static (left, right) => SqlVector.Evaluate(left, right, static (a, b) => 1 - SqlVector.Similarity(a, b)),
        ["ARRAY_INNER_PRODUCT"] = static (left, right) => SqlVector.Evaluate(left, right, SqlVector.Dot),
        ["ARRAY_DOT_PRODUCT"] = static (left, right) => SqlVector.Evaluate(left, right, SqlVector.Dot),
        ["ARRAY_NEGATIVE_INNER_PRODUCT"] = static (left, right) => SqlVector.Evaluate(left, right, static (a, b) => -SqlVector.Dot(a, b)),
        ["LIST_SELECT"] = SqlListPick.Select,
        ["ARRAY_SELECT"] = SqlListPick.Select,
        ["LIST_WHERE"] = SqlListPick.Where,
        ["ARRAY_WHERE"] = SqlListPick.Where,
        ["LIST_HAS_ANY"] = static (left, right) => SqlListSets.Has(left, right, false),
        ["ARRAY_HAS_ANY"] = static (left, right) => SqlListSets.Has(left, right, false),
        ["LIST_HAS_ALL"] = static (left, right) => SqlListSets.Has(left, right, true),
        ["ARRAY_HAS_ALL"] = static (left, right) => SqlListSets.Has(left, right, true),
        ["LIST_INTERSECT"] = SqlListSets.Intersect,
        ["ARRAY_INTERSECT"] = SqlListSets.Intersect,
        ["LIST_HAS"] = Contains,
        ["ARRAY_HAS"] = Contains,
        ["ARRAY_POSITION"] = static (list, item) => Position(list, item),
        ["ARRAY_INDEXOF"] = static (list, item) => Position(list, item),
        ["ARRAY_PUSH_BACK"] = static (list, item) => Extend(list, item, false),
        ["ARRAY_PUSH_FRONT"] = static (list, item) => Extend(list, item, true),
        ["LIST_APPEND"] = static (list, item) => Extend(list, item, false),
        ["ARRAY_APPEND"] = static (list, item) => Extend(list, item, false),
        ["LIST_PREPEND"] = static (item, list) => Extend(list, item, true),
        ["ARRAY_PREPEND"] = static (item, list) => Extend(list, item, true),
        ["ARRAY_LENGTH"] = static (list, dimension) => SqlListDimensions.Length(list, dimension),
        ["ARRAY_LOWER"] = static (list, dimension) => SqlListDimensions.Lower(list, dimension),
        ["ARRAY_UPPER"] = static (list, dimension) => SqlListDimensions.Upper(list, dimension),
        ["LIST_EXTRACT"] = Extract,
        ["LIST_ELEMENT"] = Extract,
        ["ARRAY_EXTRACT"] = Extract,
        ["LIST_CONTAINS"] = Contains,
        ["ARRAY_CONTAINS"] = Contains,
        ["LIST_POSITION"] = static (list, item) => Position(list, item),
        ["LIST_INDEXOF"] = static (list, item) => Position(list, item),
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>Single-list operations indexed by SQL function name.</summary>
    private static readonly FrozenDictionary<string, Func<IList, object?>> Unary = new Dictionary<string, Func<IList, object?>>(StringComparer.Ordinal)
    {
        ["ARRAY_LENGTH"] = static list => list.Count,
        ["ARRAY_NDIMS"] = static list => SqlListDimensions.Rank(list),
        ["LIST_COUNT"] = static list => Count(list),
        ["LIST_REVERSE"] = Reverse,
        ["ARRAY_REVERSE"] = Reverse,
        ["FLATTEN"] = Flatten,
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>Gets the names in the primitive list dispatch tables.</summary>
    internal static IEnumerable<string> PrimitiveFunctionNames
    {
        get
        {
            foreach (var name in Unary.Keys)
            {
                yield return name;
            }

            foreach (var name in Binary.Keys)
            {
                yield return name;
            }
        }
    }

    /// <summary>Binds a list scalar function.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="name">Uppercase function name.</param>
    /// <param name="args">Bound arguments.</param>
    /// <returns>Value reader.</returns>
    /// <exception cref="FormatException">Unknown function or invalid arity.</exception>
    internal static Func<T, object?> Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (name == "ARRAY_VALUE")
        {
            return SqlDeclaredReader<T>.Bind(BindArray(args), CollectionType(args, true));
        }

        if (name is "LIST_VALUE" or "LIST_PACK")
        {
            return BindPack(args);
        }

        if (name is "LIST_RESIZE" or "ARRAY_RESIZE")
        {
            return SqlListResize.Bind(name, args);
        }

        if (SqlListOperations.Supports(name))
        {
            return SqlListOperations.Bind(name, args);
        }

        if (name == "EQUI_WIDTH_BINS")
        {
            return SqlEquiBins.Bind(args);
        }

        return SqlListSlices.Supports(name) ? SqlListSlices.Bind(name, args) : BindRemaining(name, args);
    }

    /// <summary>Validates a list operand, treating blobs as scalars.</summary>
    /// <param name="value">Operand.</param>
    /// <returns>List view.</returns>
    /// <exception cref="FormatException">Unsupported scalar.</exception>
    internal static IList List(object value) => value is IList list and not byte[] ? list : throw new FormatException("Expected a list value.");

    /// <summary>Uses one-based indices with negative positions measured from the end.</summary>
    /// <param name="source">Input list.</param>
    /// <param name="position">Requested index.</param>
    /// <returns>The element or null for a missing index.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static object? Index(object? source, object? position) => Extract(source, position);

    /// <summary>Retains literal list values alongside the collection declaration.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="args">Element readers.</param>
    /// <returns>List reader with optional constant metadata.</returns>
    private static Func<T, object?> BindPack<T>(List<Func<T, object?>> args)
    {
        var declaration = CollectionType(args, false);
        if (declaration is null)
        {
            return SqlProjectionReader<T>.Bind(row => Pack(args, row), SqlStaticType.List(args));
        }

        return args.TrueForAll(static read => read.Target is SqlLiteralReader<T>)
            ? new SqlDeclaredReader<T>(row => Pack(args, row), declaration) { Constant = Pack(args, default!) }.Read
            : SqlDeclaredReader<T>.Bind(row => Pack(args, row), declaration);
    }

    /// <summary>Binds concatenation and remaining list functions.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="name">Function name.</param>
    /// <param name="args">Argument readers.</param>
    /// <returns>Bound reader.</returns>
    private static Func<T, object?> BindRemaining<T>(string name, List<Func<T, object?>> args)
    {
        if (SqlArrayJoin.Supports(name))
        {
            return SqlArrayJoin.Bind(name, args);
        }

        return SqlListConcat.Supports(name)
            ? SqlDeclaredReader<T>.Bind(row => Concat(args, row), SqlListConcat.Declaration(args))
            : SqlListAggregate.Bind(name, args) ?? Basic(name, args);
    }

    /// <summary>Binds single-list operations and binary element accessors.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="name">Uppercase function name.</param>
    /// <param name="args">Operand readers.</param>
    /// <returns>Bound function.</returns>
    /// <exception cref="FormatException">Unknown operation or invalid arity.</exception>
    private static Func<T, object?> Basic<T>(string name, List<Func<T, object?>> args)
    {
        if (args.Count == Pair && Binary.TryGetValue(name, out var binary))
        {
            return SqlDeclaredReader<T>.Bind(row => binary(args[0](row), args[1](row)), BinaryDeclaration(name, args));
        }

        if (args.Count != 1)
        {
            throw new FormatException($"Invalid arguments for {SqlQuotedNames.Decode(name)}.");
        }

        var read = args[0];
        if (name is "ARRAY_POP_BACK" or "ARRAY_POP_FRONT")
        {
            return BindPop(read, name == "ARRAY_POP_FRONT");
        }

        return Unary.TryGetValue(name, out var unary)
            ? SqlDeclaredReader<T>.Bind(row => read(row) is { } value ? unary(List(value)) : null, UnaryDeclaration(name, read))
            : throw new FormatException($"Unknown unary function {SqlQuotedNames.Decode(name)}.");
    }

    /// <summary>Determines metadata for binary list operations without evaluating operands.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="name">Function name.</param>
    /// <param name="args">Bound operands.</param>
    /// <returns>Known result declaration, or null.</returns>
    private static string? BinaryDeclaration<T>(string name, List<Func<T, object?>> args)
    {
        if (IsSelection(name))
        {
            return SqlCollectionDeclaration.List(args[0]);
        }

        return name is "LIST_EXTRACT" or "LIST_ELEMENT" or "ARRAY_EXTRACT"
            ? SqlCollectionDeclaration.ExtractDeclaration(args[0])
            : ExtensionBinaryDeclaration(name, args);
    }

    /// <summary>Identifies selection operations that retain source element types.</summary>
    /// <param name="name">Function name.</param>
    /// <returns>Whether the result contains source elements.</returns>
    private static bool IsSelection(string name) => name is "LIST_SELECT" or "ARRAY_SELECT" or "LIST_WHERE" or "ARRAY_WHERE" or "LIST_INTERSECT" or "ARRAY_INTERSECT";

    /// <summary>Determines extension or fixed binary result declarations.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="name">Function name.</param>
    /// <param name="args">Bound operands.</param>
    /// <returns>Known result declaration, or null.</returns>
    private static string? ExtensionBinaryDeclaration<T>(string name, List<Func<T, object?>> args) => name switch
    {
        "ARRAY_PUSH_BACK" or "ARRAY_PUSH_FRONT" or "LIST_APPEND" or "ARRAY_APPEND" => ExtendDeclaration(args[0], args[1]),
        "LIST_PREPEND" or "ARRAY_PREPEND" => ExtendDeclaration(args[1], args[0]),
        _ => FixedBinaryDeclaration(name),
    };

    /// <summary>Determines the fixed result type of a predicate, index or vector operation.</summary>
    /// <param name="name">Function name.</param>
    /// <returns>Result declaration.</returns>
    private static string FixedBinaryDeclaration(string name)
    {
        if (name.Contains("_HAS", StringComparison.Ordinal) || name.EndsWith("_CONTAINS", StringComparison.Ordinal))
        {
            return "BOOLEAN";
        }

        if (name.EndsWith("_POSITION", StringComparison.Ordinal) || name.EndsWith("_INDEXOF", StringComparison.Ordinal) || name is "ARRAY_LENGTH" or "ARRAY_LOWER" or "ARRAY_UPPER")
        {
            return "INTEGER";
        }

        return name == "ARRAY_CROSS_PRODUCT" ? "DOUBLE[]" : "DOUBLE";
    }

    /// <summary>Determines metadata for unary list operations.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="name">Function name.</param>
    /// <param name="read">Bound source.</param>
    /// <returns>Known result declaration, or null.</returns>
    private static string? UnaryDeclaration<T>(string name, Func<T, object?> read)
    {
        if (name is "ARRAY_LENGTH" or "ARRAY_NDIMS" or "LIST_COUNT")
        {
            return "INTEGER";
        }

        if (name == "FLATTEN")
        {
            var inner = SqlCollectionDeclaration.Element(read);
            return inner is not null && inner.EndsWith(']') ? $"{inner[..inner.LastIndexOf('[')]}[]" : null;
        }

        return SqlCollectionDeclaration.List(read);
    }

    /// <summary>Preserves a list declaration when an appended item has a compatible type.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="list">List operand.</param>
    /// <param name="item">Appended item.</param>
    /// <returns>Variable-length list declaration, or null.</returns>
    private static string? ExtendDeclaration<T>(Func<T, object?> list, Func<T, object?> item)
    {
        var element = SqlCollectionDeclaration.Element(list);
        var itemType = SqlTypeInspection.Declaration(item);
        return element is not null && (itemType == "NULL" || string.Equals(element, itemType, StringComparison.OrdinalIgnoreCase))
            ? SqlCollectionDeclaration.List(list)
            : null;
    }

    /// <summary>Keeps the declared child type when removing an element yields an empty or null list.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="read">Bound list operand.</param>
    /// <param name="front">Whether to remove the first element.</param>
    /// <returns>Bound variable-length list reader.</returns>
    private static Func<T, object?> BindPop<T>(Func<T, object?> read, bool front)
    {
        var declaration = SqlCollectionDeclaration.List(read);
        Func<T, object?> pop = row => read(row) is { } value ? Pop(List(value), front) : null;
        return declaration is null
            ? SqlStaticType.Attach(pop, SqlStaticType.Of(read) is { } type && SqlStaticType.Element(type) is { } element ? $"{element}[]" : SqlStaticType.Of(read))
            : SqlDeclaredReader<T>.Bind(pop, declaration);
    }

    /// <summary>Records a common declaration that preserves every declared element domain.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="args">Element readers.</param>
    /// <param name="fixedWidth">Whether the constructor fixes the result length.</param>
    /// <returns>Collection type or null when element evaluation is needed.</returns>
    private static string? CollectionType<T>(List<Func<T, object?>> args, bool fixedWidth)
    {
        var element = "NULL";
        foreach (var read in args)
        {
            var type = SqlCastReader<T>.TypeOf(read.Target);
            if (type == "NULL")
            {
                continue;
            }

            if (type is null || SqlSetType.Widen(element, type) is not { } common)
            {
                return null;
            }

            element = common;
        }

        return fixedWidth ? $"{element}[{args.Count}]" : $"{element}[]";
    }

    /// <summary>Evaluates the elements into a single backing array.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="args">Element readers.</param>
    /// <param name="row">Current row.</param>
    /// <returns>Read-only list.</returns>
    private static ReadOnlyCollection<object?> Pack<T>(List<Func<T, object?>> args, T row)
    {
        var packed = new object?[args.Count];
        for (var i = 0; i < packed.Length; i++)
        {
            packed[i] = args[i](row);
        }

        return Array.AsReadOnly(packed);
    }

    /// <summary>Binds a nonempty fixed array.</summary>
    /// <typeparam name="T">Source row.</typeparam>
    /// <param name="args">Element readers.</param>
    /// <returns>Array reader.</returns>
    /// <exception cref="FormatException">Missing elements.</exception>
    private static Func<T, object?> BindArray<T>(List<Func<T, object?>> args) =>
        args.Count == 0 ? throw new FormatException("ARRAY_VALUE requires at least one argument.") : row => ArrayValue(args, row);

    /// <summary>Builds a fixed array using the common SQL element type.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="args">Element readers.</param>
    /// <param name="row">Current row.</param>
    /// <returns>Fixed-length array.</returns>
    private static object ArrayValue<T>(List<Func<T, object?>> args, T row)
    {
        var items = new object?[args.Count];
        Type? first = null;
        var convert = false;
        for (var i = 0; i < items.Length; i++)
        {
            var value = args[i](row);
            items[i] = value;
            if (value is null)
            {
                continue;
            }

            first ??= value.GetType();
            convert |= value is IList || first != value.GetType();
        }

        var packed = new SqlFixedArray(items);
        if (!convert)
        {
            return packed;
        }

        SqlInferredType type = default;
        type.Observe(packed, 0);
        var column = new SqlColumn($"value {type.Declaration()}", [], []);
        return column.ConvertValue(packed)!;
    }

    /// <summary>Joins non-null list operands in input order.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="args">Operand readers.</param>
    /// <param name="row">Current row.</param>
    /// <returns>Read-only result.</returns>
    private static ReadOnlyCollection<object?> Concat<T>(List<Func<T, object?>> args, T row)
    {
        var parts = new IList[args.Count];
        var count = 0;
        var length = 0;
        foreach (var read in args)
        {
            if (read(row) is not { } part)
            {
                continue;
            }

            var list = List(part);
            parts[count] = list;
            count++;
            length = checked(length + list.Count);
        }

        var result = new object?[length];
        var offset = 0;
        for (var i = 0; i < count; i++)
        {
            parts[i].CopyTo(result, offset);
            offset += parts[i].Count;
        }

        return Array.AsReadOnly(result);
    }

    /// <summary>Counts non-null elements.</summary>
    /// <param name="list">Input list.</param>
    /// <returns>Number of present elements.</returns>
    private static int Count(IList list)
    {
        var count = 0;
        for (var i = 0; i < list.Count; i++)
        {
            if (list[i] is not null)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Copies a list in reverse order.</summary>
    /// <param name="list">Input list.</param>
    /// <returns>Reversed copy.</returns>
    private static ReadOnlyCollection<object?> Reverse(IList list)
    {
        var result = new object?[list.Count];
        for (var i = 0; i < result.Length; i++)
        {
            result[i] = list[result.Length - i - 1];
        }

        return Array.AsReadOnly(result);
    }

    /// <summary>Concatenates inner lists while preserving their elements.</summary>
    /// <param name="list">Outer list containing lists or nulls.</param>
    /// <returns>Read-only result with one level removed.</returns>
    /// <exception cref="FormatException">An inner value is not a list.</exception>
    private static ReadOnlyCollection<object?> Flatten(IList list)
    {
        var count = 0;
        for (var i = 0; i < list.Count; i++)
        {
            if (list[i] is { } value)
            {
                count = checked(count + List(value).Count);
            }
        }

        var result = new object?[count];
        var offset = 0;
        for (var i = 0; i < list.Count; i++)
        {
            if (list[i] is not { } value)
            {
                continue;
            }

            var inner = List(value);
            inner.CopyTo(result, offset);
            offset += inner.Count;
        }

        return Array.AsReadOnly(result);
    }

    /// <summary>Returns a copy without the requested end element.</summary>
    /// <param name="list">Input list.</param>
    /// <param name="front">Remove the first element.</param>
    /// <returns>Shortened list.</returns>
    private static ReadOnlyCollection<object?> Pop(IList list, bool front)
    {
        var result = new object?[Math.Max(0, list.Count - 1)];
        for (var i = 0; i < result.Length; i++)
        {
            result[i] = list[i + (front ? 1 : 0)];
        }

        return Array.AsReadOnly(result);
    }

    /// <summary>Adds an element without mutating the source.</summary>
    /// <param name="source">Input list.</param>
    /// <param name="item">New element.</param>
    /// <param name="prepend">Insert before the first element.</param>
    /// <returns>Extended list.</returns>
    private static ReadOnlyCollection<object?> Extend(object? source, object? item, bool prepend)
    {
        var list = source is null ? null : List(source);
        var result = new object?[(list?.Count ?? 0) + 1];
        list?.CopyTo(result, prepend ? 1 : 0);
        result[prepend ? 0 : result.Length - 1] = item;
        return Array.AsReadOnly(result);
    }

    /// <summary>Uses one-based indices with negative positions measured from the end.</summary>
    /// <param name="source">Input list or text.</param>
    /// <param name="position">Requested index.</param>
    /// <returns>The element or null for a missing index.</returns>
    private static object? Extract(object? source, object? position)
    {
        if (source is null || position is null)
        {
            return null;
        }

        if (source is string text)
        {
            return SqlTextSlice.Extract(text, Convert.ToInt64(position, CultureInfo.InvariantCulture));
        }

        var list = List(source);
        var index = Convert.ToInt64(position, CultureInfo.InvariantCulture);
        index = index < 0 ? list.Count + index : index - 1;
        return index >= 0 && index < list.Count ? list[(int)index] : null;
    }

    /// <summary>Checks for a present value without treating unknown as false.</summary>
    /// <param name="list">Input list.</param>
    /// <param name="item">Value to find.</param>
    /// <returns>Three-valued membership result.</returns>
    private static object? Contains(object? list, object? item) =>
        list is null || item is null ? null : SqlComparison.Box(Position(list, item).HasValue);

    /// <summary>Locates the first occurrence of an element.</summary>
    /// <param name="source">Input list.</param>
    /// <param name="needle">Value to find.</param>
    /// <returns>One-based position or null for a missing list or element.</returns>
    private static int? Position(object? source, object? needle)
    {
        if (source is null)
        {
            return null;
        }

        var list = List(source);
        for (var i = 0; i < list.Count; i++)
        {
            if (SqlComparison.Compare(list[i], needle) == 0)
            {
                return i + 1;
            }
        }

        return null;
    }
}
