// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Collections.ObjectModel;

namespace ReactiveDB;

/// <summary>Copies, sorts and deduplicates SQL lists.</summary>
internal static class SqlListOperations
{
    /// <summary>Maximum normal sort arguments.</summary>
    private const int SortArguments = 3;

    /// <summary>Null option index.</summary>
    private const int NullIndex = 2;

    /// <summary>Supported SQL names.</summary>
    private static readonly string[] Names =
    [
        "LIST_GRADE_UP", "ARRAY_GRADE_UP", "GRADE_UP", "LIST_SORT", "ARRAY_SORT", "LIST_REVERSE_SORT", "ARRAY_REVERSE_SORT",
        "UNPIVOT_LIST", "LIST_DISTINCT", "ARRAY_DISTINCT", "LIST_UNIQUE", "ARRAY_UNIQUE", "LIST_ZIP", "ARRAY_ZIP",
    ];

    /// <summary>Shares numeric equality and hashing with scalar SQL joins.</summary>
    private static readonly SqlJoinKeys ScalarKeys = new([], false);

    /// <summary>Identifies supported names.</summary>
    /// <param name="name">Function name.</param>
    /// <returns>Whether supported.</returns>
    internal static bool Supports(string name) => Array.IndexOf(Names, name) >= 0;

    /// <summary>Binds list ordering and set functions.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="name">Function name.</param>
    /// <param name="args">Argument readers.</param>
    /// <returns>Bound reader.</returns>
    /// <exception cref="FormatException">Invalid arity.</exception>
    internal static Func<T, object?> Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (name == "UNPIVOT_LIST")
        {
            return row => Unpivot(args, row);
        }

        if (name is "LIST_ZIP" or "ARRAY_ZIP")
        {
            return SqlListZip.Bind(args);
        }

        var reverse = name.EndsWith("REVERSE_SORT", StringComparison.Ordinal);
        var grade = name.EndsWith("GRADE_UP", StringComparison.Ordinal);
        var sort = grade || name.EndsWith("SORT", StringComparison.Ordinal);

        if (args.Count < 1 || args.Count > Maximum(sort, reverse))
        {
            throw new FormatException($"Invalid arguments for {name}.");
        }

        if (sort)
        {
            return Declare(row => Sort(args, row, reverse, grade), args[0], grade, "BIGINT[]");
        }

        var countOnly = name.EndsWith("UNIQUE", StringComparison.Ordinal);
        return Declare(
            row => args[0](row) is { } source ? Distinct(SqlList.List(source), countOnly) : null,
            args[0],
            countOnly,
            "INTEGER");
    }

    /// <summary>Retains collection metadata without observing a source row.</summary>
    /// <typeparam name="T">Source row type.</typeparam>
    /// <param name="read">Existing operation reader.</param>
    /// <param name="source">Collection operand.</param>
    /// <param name="replace">Whether the operation changes the result type.</param>
    /// <param name="replacement">Declared result for a known collection operand.</param>
    /// <returns>The reader carrying available result metadata.</returns>
    private static Func<T, object?> Declare<T>(Func<T, object?> read, Func<T, object?> source, bool replace, string replacement)
    {
        var declaration = SqlCollectionDeclaration.List(source);
        return SqlDeclaredReader<T>.Bind(read, replace && declaration is not null ? replacement : declaration);
    }

    /// <summary>Constructs a list with a common SQL element type.</summary>
    /// <typeparam name="T">Source row type.</typeparam>
    /// <param name="args">Element readers.</param>
    /// <param name="row">Source row.</param>
    /// <returns>Converted list.</returns>
    /// <exception cref="FormatException">Incompatible source types.</exception>
    private static object Unpivot<T>(List<Func<T, object?>> args, T row)
    {
        var items = new object?[args.Count];
        for (var index = 0; index < items.Length; index++)
        {
            items[index] = args[index](row);
        }

        var values = Array.AsReadOnly(items);
        try
        {
            SqlInferredType type = default;
            type.Observe(values, 0);
            return new SqlColumn($"value {type.Declaration()}", [], []).ConvertValue(values)!;
        }
        catch (FormatException error)
        {
            throw new FormatException("UNPIVOT_LIST cannot combine source types; use an explicit CAST.", error);
        }
    }

    /// <summary>Gets valid arity.</summary>
    /// <param name="sort">Sort flag.</param>
    /// <param name="reverse">Reverse flag.</param>
    /// <returns>Maximum.</returns>
    private static int Maximum(bool sort, bool reverse)
    {
        if (!sort)
        {
            return 1;
        }

        return reverse ? NullIndex : SortArguments;
    }

    /// <summary>Counts unique values or returns them in first occurrence order.</summary>
    /// <param name="source">List operand.</param>
    /// <param name="countOnly">Skip materializing the output list.</param>
    /// <returns>Number of distinct elements or a read-only result.</returns>
    private static object Distinct(IList source, bool countOnly)
    {
        List<object?>? output = countOnly ? null : [];
        var count = Collect(source, output);
        return output is null ? (object)count : output.AsReadOnly();
    }

    /// <summary>Uses content hashes for nested lists and SQL equality for scalar keys.</summary>
    /// <param name="source">Input values.</param>
    /// <param name="output">Optional destination in insertion order.</param>
    /// <returns>Distinct non-null element count.</returns>
    private static int Collect(IList source, List<object?>? output)
    {
        var seen = new HashSet<object>(ScalarKeys);
        for (var i = 0; i < source.Count; i++)
        {
            if (source[i] is not { } element)
            {
                continue;
            }

            if (seen.Add(element))
            {
                output?.Add(element);
            }
        }

        return seen.Count;
    }

    /// <summary>Sorts a detached copy, propagating null options.</summary>
    /// <typeparam name="T">Input type.</typeparam>
    /// <param name="args">List and ordering expressions.</param>
    /// <param name="row">Current input.</param>
    /// <param name="reverse">Use descending order with an optional null placement.</param>
    /// <param name="grade">Return one-based positions.</param>
    /// <returns>Sorted list or SQL null.</returns>
    private static ReadOnlyCollection<object?>? Sort<T>(List<Func<T, object?>> args, T row, bool reverse, bool grade)
    {
        if (args[0](row) is not { } input)
        {
            return null;
        }

        var source = SqlList.List(input);
        var nullIndex = reverse ? 1 : NullIndex;
        var direction = !reverse && args.Count > 1 ? args[1](row) : "ASC";
        var nulls = args.Count > nullIndex ? args[nullIndex](row) : "NULLS LAST";
        if (direction is null || nulls is null)
        {
            return null;
        }

        var descending = reverse || Option(direction, "ASC", "DESC");
        var first = Option(nulls, "NULLS LAST", "NULLS FIRST");
        if (grade)
        {
            return Grade(source, first, descending);
        }

        var values = new object?[source.Count];
        source.CopyTo(values, 0);
        Array.Sort(values, (left, right) => Compare(left, right, first, descending));
        return Array.AsReadOnly(values);
    }

    /// <summary>Sorts original positions with stable tie ordering.</summary>
    /// <param name="source">Input list.</param>
    /// <param name="first">Nulls first.</param>
    /// <param name="descending">Descending values.</param>
    /// <returns>One-based indices.</returns>
    private static ReadOnlyCollection<object?> Grade(IList source, bool first, bool descending)
    {
        if (source is Array and not object?[])
        {
            var copy = new object?[source.Count];
            source.CopyTo(copy, 0);
            source = copy;
        }

        var values = new object?[source.Count];
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = (long)i + 1;
        }

        Array.Sort(values, (left, right) =>
        {
            var a = (long)left!;
            var b = (long)right!;
            var order = Compare(source[(int)a - 1], source[(int)b - 1], first, descending);
            return order == 0 ? a.CompareTo(b) : order;
        });
        return Array.AsReadOnly(values);
    }

    /// <summary>Compares sorted elements.</summary>
    /// <param name="left">First.</param>
    /// <param name="right">Second.</param>
    /// <param name="first">Nulls first.</param>
    /// <param name="descending">Descending.</param>
    /// <returns>Order.</returns>
    private static int Compare(object? left, object? right, bool first, bool descending)
    {
        if (left is null)
        {
            if (right is null)
            {
                return 0;
            }

            return first ? -1 : 1;
        }

        if (right is null)
        {
            return first ? 1 : -1;
        }

        var result = SqlComparison.Compare(left, right);
        return descending ? -Math.Sign(result) : result;
    }

    /// <summary>Validates an ordering option.</summary>
    /// <param name="value">Option value.</param>
    /// <param name="negative">False option.</param>
    /// <param name="positive">True option.</param>
    /// <returns>Selected option.</returns>
    /// <exception cref="FormatException">Invalid option.</exception>
    private static bool Option(object? value, string negative, string positive)
    {
        var text = value as string;
        if (string.Equals(text, positive, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return string.Equals(text, negative, StringComparison.OrdinalIgnoreCase) ? false : throw new FormatException("Invalid list ordering option.");
    }
}
