// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Collections.Frozen;

namespace ReactiveDB;

/// <summary>Resolves list reductions and evaluates each row independently.</summary>
internal static class SqlListAggregate
{
    /// <summary>Number of operands without a separator.</summary>
    private const int Pair = 2;

    /// <summary>String aggregation operation.</summary>
    private const string Join = "STRING_AGG";

    /// <summary>Prefix used by the scalar list reduction binder.</summary>
    private const string Prefix = "LIST_";

    /// <summary>Case-insensitive SQL names mapped to their canonical operations.</summary>
    private static readonly FrozenDictionary<string, string> Operations = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        [SqlBitStringAggregate.Name] = SqlBitStringAggregate.Name,
        ["BITSTRING"] = SqlBitStringAggregate.Name,
        [SqlHistogram.Name] = SqlHistogram.Name,
        [SqlHistogram.Exact] = SqlHistogram.Exact,
        [SqlTopK.Name] = SqlTopK.Name,
        [SqlApproxDistinct.Name] = SqlApproxDistinct.Name,
        [SqlEntropy.Name] = SqlEntropy.Name,
        ["FSUM"] = "FSUM",
        ["SUMKAHAN"] = "SUMKAHAN",
        ["KAHAN_SUM"] = "FSUM",
        ["FAVG"] = "FAVG",
        ["GEOMEAN"] = "GEOMEAN",
        ["GEOMETRIC_MEAN"] = "GEOMETRIC_MEAN",
        ["SUM"] = "SUM",
        ["SUM_NO_OVERFLOW"] = "SUM",
        ["AVG"] = "AVG",
        ["MEAN"] = "AVG",
        ["MIN"] = "MIN",
        ["MEDIAN"] = "MEDIAN",
        ["MAD"] = "MAD",
        [SqlDigest.Name] = SqlDigest.Name,
        [SqlQuantile.ReservoirName] = SqlQuantile.ReservoirName,
        ["QUANTILE"] = "QUANTILE_DISC",
        ["QUANTILE_DISC"] = "QUANTILE_DISC",
        ["QUANTILE_CONT"] = "QUANTILE_CONT",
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
        ["BIT_AND"] = "BIT_AND",
        ["BIT_OR"] = "BIT_OR",
        ["BIT_XOR"] = "BIT_XOR",
        [Join] = Join,
        ["GROUP_CONCAT"] = Join,
        ["LISTAGG"] = Join,
        ["PRODUCT"] = "PRODUCT",
        ["VAR_POP"] = "VAR_POP",
        ["VARIANCE_POP"] = "VAR_POP",
        ["VAR_SAMP"] = "VAR_SAMP",
        ["VAR_SAMPLE"] = "VAR_SAMP",
        ["VARIANCE"] = "VAR_SAMP",
        ["STDDEV_POP"] = "STDDEV_POP",
        ["STDDEV_SAMP"] = "STDDEV_SAMP",
        ["STDDEV"] = "STDDEV_SAMP",
        ["SEM"] = "SEM",
        ["SKEWNESS"] = "SKEWNESS",
        ["KURTOSIS"] = "KURTOSIS",
        ["KURTOSIS_POP"] = "KURTOSIS_POP",
    }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);

    /// <summary>Named list reduction functions.</summary>
    private static readonly FrozenSet<string> NamedFunctions = new[] { "LIST_AGGREGATE", "LIST_AGGR", "ARRAY_AGGREGATE", "ARRAY_AGGR" }.ToFrozenSet(StringComparer.Ordinal);

    /// <summary>Gets the names accepted by the named and short-form reduction tables.</summary>
    internal static IEnumerable<string> FunctionNames
    {
        get
        {
            foreach (var name in NamedFunctions)
            {
                yield return name;
            }

            foreach (var operation in Operations.Keys)
            {
                yield return Prefix + operation;
            }
        }
    }

    /// <summary>Binds short forms and literal names once. Other names resolve for each row and declare VARIANT.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="name">Scalar function.</param>
    /// <param name="args">Operand readers.</param>
    /// <returns>Bound expression or null for other functions.</returns>
    /// <exception cref="FormatException">Invalid argument count.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (NamedFunctions.Contains(name))
        {
            if (args.Count is < Pair or > Pair + Pair)
            {
                throw new FormatException("Expected a list, aggregate name and up to two parameters.");
            }

            Func<T, object?> read = row => Named(args, row);
            return args[1].Target is SqlLiteralReader<T> { Value: string literal } && Operations.TryGetValue(literal, out var namedOperation)
                ? Declare(args, read, namedOperation, named: true)
                : SqlDeclaredReader<T>.Bind(read, SqlVariantTypes.Declaration);
        }

        if (name == "ARRAY_MAD")
        {
            return Declare(args, Direct(args, "MAD"), "MAD", named: false);
        }

        return name == "LIST_COUNT" || !name.StartsWith(Prefix, StringComparison.Ordinal) || !Operations.TryGetValue(name[Prefix.Length..], out var operation)
            ? null
            : Declare(args, Direct(args, operation), operation, named: false);
    }

    /// <summary>Checks for a function that takes the aggregate name as an argument.</summary>
    /// <param name="name">Scalar function.</param>
    /// <returns>Whether an argument selects the reduction.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static bool IsNamed(string name) => NamedFunctions.Contains(name);

    /// <summary>Finds the reduction applied by a short form.</summary>
    /// <param name="name">Scalar function.</param>
    /// <returns>Normalized reduction, or null for another function.</returns>
    internal static string? Operation(string name)
    {
        if (name == "ARRAY_MAD")
        {
            return "MAD";
        }

        return name.StartsWith(Prefix, StringComparison.Ordinal) && Operations.TryGetValue(name[Prefix.Length..], out var operation) ? operation : null;
    }

    /// <summary>Retains a safe result declaration without evaluating an operand.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="args">Bound arguments.</param>
    /// <param name="read">Existing evaluator.</param>
    /// <param name="operation">Canonical aggregate name.</param>
    /// <param name="named">Whether the aggregate name is an explicit argument.</param>
    /// <returns>The result reader with known metadata when available.</returns>
    private static Func<T, object?> Declare<T>(List<Func<T, object?>> args, Func<T, object?> read, string operation, bool named)
    {
        var element = args.Count == 0 ? null : SqlCollectionDeclaration.Element(args[0]);
        if (element is null)
        {
            return Type(ScalarResult(operation, null));
        }

        var declaration = ReductionDeclaration(operation, element, named && args.Count == Pair + 1);
        if (operation is "SUM" or "AVG" && declaration is not null && args.Count == (named ? Pair : 1))
        {
            return NumericReader(args[0], operation == "AVG", declaration);
        }

        return Type(declaration);

        Func<T, object?> Type(string? result) =>
            result is null ? SqlStaticType.Attach(read, StaticResult(args, operation, named)) : SqlDeclaredReader<T>.Bind(read, result);
    }

    /// <summary>Finds result types that only projections use.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="args">Function operands.</param>
    /// <param name="operation">Normalized reduction.</param>
    /// <param name="named">Whether the reduction is an operand.</param>
    /// <returns>Result declaration or null.</returns>
    private static string? StaticResult<T>(List<Func<T, object?>> args, string operation, bool named) =>
        args.Count == 0 || SqlStaticType.Element(SqlStaticType.Of(args[0])) is not { } element
            ? null
            : ReductionDeclaration(operation, element, named && args.Count == Pair + 1)
                ?? SqlReductionType.Measured(operation, element, Fractions(args, operation, named ? Pair : 1));

    /// <summary>Finds constant quantile fractions, which decide the digits of the result.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="args">Function operands.</param>
    /// <param name="operation">Normalized reduction.</param>
    /// <param name="offset">Position of the fractions.</param>
    /// <returns>Quantile, or null for another reduction or fractions that vary.</returns>
    private static SqlQuantile? Fractions<T>(List<Func<T, object?>> args, string operation, int offset)
    {
        var target = SqlQuantile.Supports(operation) && args.Count == offset + 1 ? args[offset].Target : null;
        return target switch
        {
            SqlLiteralReader<T> literal => new(operation, literal.Value),
            SqlDeclaredReader<T> { Constant: { } fractions } => new(operation, fractions),
            _ => null,
        };
    }

    /// <summary>Retains scalar sum semantics and binds the storage declaration without allocating group state.</summary>
    /// <typeparam name="T">Source row.</typeparam>
    /// <param name="input">Typed list or array.</param>
    /// <param name="average">Divide the total by the non-null count.</param>
    /// <param name="declaration">Widened result type.</param>
    /// <returns>Null-preserving list reduction.</returns>
    private static Func<T, object?> NumericReader<T>(Func<T, object?> input, bool average, string declaration)
    {
        return SqlDeclaredReader<T>.Bind(Reduce, declaration);

        object? Reduce(T row)
        {
            if (input(row) is not { } value)
            {
                return null;
            }

            var list = SqlList.List(value);
            SqlSum total = default;
            var count = 0;
            for (var index = 0; index < list.Count; index++)
            {
                if (list[index] is not { } number)
                {
                    continue;
                }

                total.Add(number, false);
                count++;
            }

            if (count == 0)
            {
                return null;
            }

            return average ? total.Average(count) : total.Value;
        }
    }

    /// <summary>Resolves supported result types for a known list element declaration.</summary>
    /// <param name="operation">Canonical reduction name.</param>
    /// <param name="element">Declared element type.</param>
    /// <param name="limited">Whether a named reduction has an extra argument.</param>
    /// <returns>The result declaration, or null when it cannot be determined safely.</returns>
    private static string? ReductionDeclaration(string operation, string element, bool limited)
    {
        if (operation is "MIN" or "MAX")
        {
            return limited ? $"{element}[]" : element;
        }

        if (operation is "FIRST" or "LAST" or "ANY_VALUE" or "MODE")
        {
            return element;
        }

        return operation == "LIST" ? $"{element}[]" : ScalarResult(operation, element);
    }

    /// <summary>Resolves scalar reductions whose output type differs from the element type.</summary>
    /// <param name="operation">Canonical reduction name.</param>
    /// <param name="element">Declared element type, or null when unknown.</param>
    /// <returns>Known output type, or null for dynamic numeric results.</returns>
    private static string? ScalarResult(string operation, string? element) => operation switch
    {
        "BOOL_AND" or "BOOL_OR" when element is not null && SqlCast.ScalarName(element) == "BOOLEAN" => "BOOLEAN",
        Join => "VARCHAR",
        _ => SqlReductionType.Resolve(operation, element),
    };

    /// <summary>Binds an aggregate named by a list function.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="args">Operand readers.</param>
    /// <param name="operation">Canonical reduction.</param>
    /// <returns>Bound list reducer.</returns>
    /// <exception cref="FormatException">Invalid argument count.</exception>
    private static Func<T, object?> Direct<T>(List<Func<T, object?>> args, string operation)
    {
        if (operation == SqlBitStringAggregate.Name)
        {
            return row => BitString(args, row, 1);
        }

        if (operation == SqlHistogram.Exact)
        {
            return row => SqlHistogram.Reduce(args, row, operation, 1);
        }

        if (operation == SqlTopK.Name)
        {
            return row => SqlTopK.Reduce(args, row, Pair);
        }

        if (SqlQuantile.Supports(operation))
        {
            return row => Quantile(args, row, operation, Pair);
        }

        if (args.Count != 1)
        {
            throw new FormatException($"LIST_{operation} expects one list.");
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

        if (operation == SqlBitStringAggregate.Name)
        {
            return BitString(args, row, Pair);
        }

        if (SqlHistogram.Supports(operation))
        {
            return SqlHistogram.Reduce(args, row, operation, Pair);
        }

        if (operation == SqlTopK.Name)
        {
            return SqlTopK.Reduce(args, row, Pair + 1);
        }

        return SqlQuantile.Supports(operation) ? Quantile(args, row, operation, Pair + 1) : Ordinary(args, row, operation);
    }

    /// <summary>Collects occupied positions with optional inclusive bounds.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="args">Operand readers.</param>
    /// <param name="row">Input row.</param>
    /// <param name="offset">First optional operand.</param>
    /// <returns>Bit string or null for no observations.</returns>
    /// <exception cref="FormatException">Invalid operand count or bounds.</exception>
    private static BitString? BitString<T>(List<Func<T, object?>> args, T row, int offset)
    {
        if (args.Count != offset && args.Count != offset + Pair)
        {
            throw new FormatException("Expected a list and optional minimum and maximum.");
        }

        var bounds = args.Count == offset ? null : SqlBitStringAggregate.Bounds(args[offset](row), args[offset + 1](row));
        if (args[0](row) is not { } input)
        {
            return null;
        }

        var aggregate = new SqlBitStringAggregate(bounds);
        var populated = false;
        foreach (var value in SqlList.List(input))
        {
            if (value is null)
            {
                continue;
            }

            aggregate.Add(value);
            populated = true;
        }

        return populated ? aggregate.Result() : null;
    }

    /// <summary>Applies an ordinary aggregate with an optional delimiter.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="args">Operand readers.</param>
    /// <param name="row">Current input row.</param>
    /// <param name="operation">Canonical reduction.</param>
    /// <returns>Reduced value.</returns>
    /// <exception cref="FormatException">Invalid separator.</exception>
    private static object? Ordinary<T>(List<Func<T, object?>> args, T row, string operation)
    {
        if (operation is "MIN" or "MAX" && args.Count == Pair + 1)
        {
            return Extrema(args, row, operation);
        }

        var separator = ",";
        if (args.Count > Pair)
        {
            if (operation != Join || args.Count != Pair + 1)
            {
                throw new FormatException("Only text aggregation accepts a separator.");
            }

            separator = args[Pair](row) is { } delimiter ? SqlMath.Text(delimiter) : null;
        }

        return args[0](row) is { } value ? Evaluate(SqlList.List(value), operation, separator) : null;
    }

    /// <summary>Selects ordered non-null extreme values.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="args">Argument readers.</param>
    /// <param name="row">Current row.</param>
    /// <param name="operation">Extreme operation.</param>
    /// <returns>Selected values or null.</returns>
    /// <exception cref="FormatException">Invalid limit.</exception>
    private static object?[]? Extrema<T>(List<Func<T, object?>> args, T row, string operation)
    {
        var limit = args[Pair](row);
        if (!SqlComparison.IsNumber(limit) || SqlWideMath.ToDouble(limit) is not (>= 1 and <= int.MaxValue))
        {
            throw new FormatException("Expected a positive integer limit.");
        }

        var number = SqlWideMath.ToDecimal(limit);
        if (!decimal.IsInteger(number))
        {
            throw new FormatException("Expected a positive integer limit.");
        }

        if (args[0](row) is not { } input)
        {
            return null;
        }

        var values = new List<object?>();
        foreach (var value in SqlList.List(input))
        {
            if (value is not null)
            {
                values.Add(value);
            }
        }

        if (values.Count == 0)
        {
            return null;
        }

        values.Sort(SqlComparison.Values);
        if (operation == "MAX")
        {
            values.Reverse();
        }

        var result = new object?[Math.Min(values.Count, (int)number)];
        values.CopyTo(0, result, 0, result.Length);
        return result;
    }

    /// <summary>Computes a quantile over non-null list elements.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="args">Operand readers.</param>
    /// <param name="row">Input row.</param>
    /// <param name="operation">Canonical reduction.</param>
    /// <param name="arity">Required number of operands.</param>
    /// <returns>Quantile or list of quantiles.</returns>
    /// <exception cref="FormatException">Missing or excess operand.</exception>
    private static object? Quantile<T>(List<Func<T, object?>> args, T row, string operation, int arity)
    {
        if (operation == SqlQuantile.ReservoirName)
        {
            var reservoir = SqlQuantile.Reservoir(args.Count - arity + 1, (args, arity, row), static (input, index) => input.args[input.arity - 1 + index](input.row));
            return args[0](row) is { } cells ? reservoir.Reduce(SqlList.List(cells)) : null;
        }

        if (args.Count != arity)
        {
            throw new FormatException("Expected a quantile fraction or list of fractions.");
        }

        var quantile = new SqlQuantile(operation, args[^1](row));
        return args[0](row) is { } value ? quantile.Reduce(SqlList.List(value)) : null;
    }

    /// <summary>Reuses the SQL aggregate state for grouped operations.</summary>
    /// <param name="list">Source list.</param>
    /// <param name="operation">Canonical name.</param>
    /// <param name="separator">String delimiter.</param>
    /// <returns>Reduction result.</returns>
    private static object? Evaluate(IList list, string operation, string? separator) => operation switch
    {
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
                product = (product ?? 1) * SqlWideMath.ToDouble(value);
            }
        }

        return product;
    }
}
