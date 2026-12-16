// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Collections.Frozen;
using System.Globalization;

namespace ReactiveDB;

/// <summary>Resolves list reductions and evaluates each row independently.</summary>
internal static class SqlListAggregate
{
    /// <summary>Number of operands without a separator.</summary>
    private const int Pair = 2;

    /// <summary>String aggregation operation.</summary>
    private const string Join = "STRING_AGG";

    /// <summary>Case-insensitive SQL names mapped to their canonical operations.</summary>
    private static readonly FrozenDictionary<string, string> Operations = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["SUM"] = "SUM",
        ["AVG"] = "AVG",
        ["MEAN"] = "AVG",
        ["MIN"] = "MIN",
        ["MEDIAN"] = "MEDIAN",
        ["MODE"] = "MODE",
        ["MAX"] = "MAX",
        ["FIRST"] = "FIRST",
        ["ARBITRARY"] = "FIRST",
        ["LAST"] = "LAST",
        ["ANY_VALUE"] = "ANY_VALUE",
        ["COUNT"] = "COUNT",
        ["LIST"] = "LIST",
        ["ARRAY_AGG"] = "LIST",
        ["BOOL_AND"] = "BOOL_AND",
        ["BOOL_OR"] = "BOOL_OR",
        [Join] = Join,
        ["GROUP_CONCAT"] = Join,
        ["LISTAGG"] = Join,
        ["PRODUCT"] = "PRODUCT",
        ["VAR_POP"] = "VAR_POP",
        ["VAR_SAMP"] = "VAR_SAMP",
        ["VARIANCE"] = "VAR_SAMP",
        ["STDDEV_POP"] = "STDDEV_POP",
        ["STDDEV_SAMP"] = "STDDEV_SAMP",
        ["STDDEV"] = "STDDEV_SAMP",
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <summary>Named list reduction functions.</summary>
    private static readonly FrozenSet<string> NamedFunctions = new[] { "LIST_AGGREGATE", "LIST_AGGR", "ARRAY_AGGREGATE", "ARRAY_AGGR" }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>Binds short forms once and resolves named aggregates at evaluation time.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="name">Scalar function.</param>
    /// <param name="args">Operand readers.</param>
    /// <returns>Bound expression or null for other functions.</returns>
    /// <exception cref="FormatException">Invalid argument count.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (NamedFunctions.Contains(name))
        {
            if (args.Count is < Pair or > Pair + 1)
            {
                throw new FormatException("Expected a list, an aggregate name and an optional separator.");
            }

            return row => Named(args, row);
        }

        const string prefix = "LIST_";
        if (name == "LIST_COUNT" || !name.StartsWith(prefix, StringComparison.Ordinal) || !Operations.TryGetValue(name[prefix.Length..], out var operation))
        {
            return null;
        }

        if (args.Count != 1)
        {
            throw new FormatException($"{name} expects one list.");
        }

        return row => args[0](row) is { } value ? Evaluate(SqlList.List(value), operation, ",") : null;
    }

    /// <summary>Validates a named reduction and evaluates its list.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="args">Operand readers.</param>
    /// <param name="row">Input row.</param>
    /// <returns>Scalar result or null.</returns>
    /// <exception cref="FormatException">Unsupported operation or separator.</exception>
    private static object? Named<T>(List<Func<T, object?>> args, T row)
    {
        if (args[1](row) is not string name || !Operations.TryGetValue(name, out var operation))
        {
            throw new FormatException("Unknown list aggregate.");
        }

        var separator = ",";
        if (args.Count > Pair)
        {
            if (operation != Join)
            {
                throw new FormatException("Only text aggregation accepts a separator.");
            }

            separator = args[Pair](row) is { } delimiter ? SqlMath.Text(delimiter) : null;
        }

        return args[0](row) is { } value ? Evaluate(SqlList.List(value), operation, separator) : null;
    }

    /// <summary>Reuses the SQL aggregate state for grouped operations.</summary>
    /// <param name="list">Source list.</param>
    /// <param name="operation">Canonical name.</param>
    /// <param name="separator">String delimiter.</param>
    /// <returns>Reduction result.</returns>
    private static object? Evaluate(IList list, string operation, string? separator) => operation switch
    {
        _ when operation.EndsWith("_POP", StringComparison.Ordinal) || operation.EndsWith("_SAMP", StringComparison.Ordinal) => Dispersion(list, operation),
        "BOOL_AND" => SqlAggregate<object?>.ReduceList(list, "MIN", BooleanValue, null),
        "BOOL_OR" => SqlAggregate<object?>.ReduceList(list, "MAX", BooleanValue, null),
        "PRODUCT" => Product(list),
        _ => SqlAggregate<object?>.ReduceList(list, operation, static value => value, separator),
    };

    /// <summary>Checks the operand of a logical reduction.</summary>
    /// <param name="value">Current element.</param>
    /// <returns>Original Boolean or null.</returns>
    /// <exception cref="FormatException">Non-Boolean value.</exception>
    private static object? BooleanValue(object? value) => value is null or bool ? value : throw new FormatException("Expected Boolean elements.");

    /// <summary>Multiplies all non-null elements.</summary>
    /// <param name="list">Input list.</param>
    /// <returns>Product or null for no values.</returns>
    private static double? Product(IList list)
    {
        double? product = null;
        for (var i = 0; i < list.Count; i++)
        {
            if (list[i] is { } value)
            {
                product = (product ?? 1) * Convert.ToDouble(value, CultureInfo.InvariantCulture);
            }
        }

        return product;
    }

    /// <summary>Uses Welford's online update to avoid subtracting large sums of squares.</summary>
    /// <param name="list">Input list.</param>
    /// <param name="operation">Population or sample statistic.</param>
    /// <returns>Variance or standard deviation, or null for insufficient data.</returns>
    private static double? Dispersion(IList list, string operation)
    {
        var count = 0;
        var mean = 0D;
        var squares = 0D;
        for (var i = 0; i < list.Count; i++)
        {
            if (list[i] is not { } element)
            {
                continue;
            }

            var value = Convert.ToDouble(element, CultureInfo.InvariantCulture);
            count++;
            var delta = value - mean;
            mean += delta / count;
            squares += delta * (value - mean);
        }

        var divisor = operation.EndsWith("_SAMP", StringComparison.Ordinal) ? count - 1 : count;
        if (divisor <= 0)
        {
            return null;
        }

        var variance = squares / divisor;
        return operation.StartsWith("STDDEV", StringComparison.Ordinal) ? Math.Sqrt(variance) : variance;
    }
}
