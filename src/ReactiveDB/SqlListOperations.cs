// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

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
        "LIST_SORT", "ARRAY_SORT", "LIST_REVERSE_SORT", "ARRAY_REVERSE_SORT",
        "LIST_DISTINCT", "ARRAY_DISTINCT", "LIST_UNIQUE", "ARRAY_UNIQUE",
    ];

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
        var reverse = name.EndsWith("REVERSE_SORT", StringComparison.Ordinal);
        var sort = name.EndsWith("SORT", StringComparison.Ordinal);

        if (args.Count < 1 || args.Count > Maximum(sort, reverse))
        {
            throw new FormatException($"Invalid arguments for {name}.");
        }

        return row => Read(name, args, row, sort, reverse);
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

    /// <summary>Reads arguments.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="name">Function.</param>
    /// <param name="args">Readers.</param>
    /// <param name="row">Row.</param>
    /// <param name="sort">Sort flag.</param>
    /// <param name="reverse">Reverse flag.</param>
    /// <returns>Result.</returns>
    private static object? Read<T>(string name, List<Func<T, object?>> args, T row, bool sort, bool reverse)
    {
        var values = new object?[args.Count];
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = args[i](row);
        }

        return Evaluate(name, values, sort, reverse);
    }

    /// <summary>Evaluates a copied list.</summary>
    /// <param name="name">Function.</param>
    /// <param name="args">Values.</param>
    /// <param name="sort">Sort operation.</param>
    /// <param name="reverse">Descending default.</param>
    /// <returns>Read-only list or count.</returns>
    private static object? Evaluate(string name, object?[] args, bool sort, bool reverse)
    {
        if (Array.Exists(args, static value => value is null))
        {
            return null;
        }

        var source = SqlList.List(args[0]!);
        var values = new List<object?>();
        foreach (var value in source)
        {
            if (sort || (value is not null && !values.Exists(item => SqlComparison.Compare(item, value) == 0)))
            {
                values.Add(value);
            }
        }

        if (!sort)
        {
            return name.EndsWith("UNIQUE", StringComparison.Ordinal) ? values.Count : values.AsReadOnly();
        }

        return Sort(values, args, reverse);
    }

    /// <summary>Sorts the copied elements.</summary>
    /// <param name="values">Copied elements.</param>
    /// <param name="args">Arguments.</param>
    /// <param name="reverse">Descending default.</param>
    /// <returns>Read-only result.</returns>
    private static System.Collections.ObjectModel.ReadOnlyCollection<object?> Sort(List<object?> values, object?[] args, bool reverse)
    {
        var descending = reverse;
        var nullIndex = reverse ? 1 : NullIndex;
        if (!reverse && args.Length > 1)
        {
            descending = Option(args[1], "ASC", "DESC");
        }

        var first = args.Length > nullIndex && Option(args[nullIndex], "NULLS LAST", "NULLS FIRST");
        values.Sort((left, right) => Compare(left, right, first, descending));
        return values.AsReadOnly();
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
