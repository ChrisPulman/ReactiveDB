// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB;

/// <summary>Finds a scalar extremum after compatible numeric or temporal promotion.</summary>
internal static class SqlScalarExtrema
{
    /// <summary>Binds a variadic scalar comparison.</summary>
    /// <typeparam name="T">Input row type.</typeparam>
    /// <param name="name">Uppercase function name.</param>
    /// <param name="args">Operand readers.</param>
    /// <returns>Selector or null for unrelated functions.</returns>
    /// <exception cref="FormatException">No operands.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (name is not ("GREATEST" or "LEAST"))
        {
            return null;
        }

        if (args.Count == 0)
        {
            throw new FormatException("Scalar extrema require at least one operand.");
        }

        var greatest = name == "GREATEST";
        var policy = SqlCollatedReader<T>.Resolve([.. args]);
        var compare = policy.Compare(SqlComparison.Compare);
        Func<T, object?> select = row => Select(args, row, greatest, compare);
        var type = SharedType(args);
        if (type is null && args.TrueForAll(static read => SqlIntegerMath.KnownInteger(SqlCast.ScalarDeclaration(read))))
        {
            var promoted = SqlConditional<T>.Bind(args, select);
            return SqlProjectionReader<T>.Bind(promoted, SqlTypeInspection.Declaration(promoted));
        }

        return SqlCollatedReader<T>.Inherit(SqlProjectionReader<T>.Bind(select, type ?? Combined(args)), policy);
    }

    /// <summary>Shares the scalar fallback slot with integer math functions.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="name">Function.</param>
    /// <param name="args">Readers.</param>
    /// <returns>Bound selector or null.</returns>
    internal static Func<T, object?>? OrInteger<T>(string name, List<Func<T, object?>> args) =>
        SqlFormat.Bind(name, args) ?? SqlConstantOrNull.Bind(name, args) ?? SqlImplicitCast.Bind(name, args)
        ?? Bind(name, args) ?? SqlIntegerMath.Bind(name, args) ?? SqlLogarithms.Bind(name, args);

    /// <summary>Retains homogeneous declarations without imposing new conversions on mixed calls.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="args">Operand readers.</param>
    /// <returns>Shared declaration if known.</returns>
    private static string? SharedType<T>(List<Func<T, object?>> args)
    {
        var first = SqlTypeInspection.Declaration(args[0]);
        return args.TrueForAll(read => SqlTypeInspection.Declaration(read) == first) ? first : null;
    }

    /// <summary>Finds the type of operands that are promoted while they are compared.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="args">Operands.</param>
    /// <returns>Result declaration or null.</returns>
    private static string? Combined<T>(List<Func<T, object?>> args)
    {
        var common = SqlStaticType.Common(args);
        return common == "REAL" && args.Exists(static read => SqlOperatorType.Name(SqlStaticType.Of(read)) is not ("REAL" or SqlStaticType.Untyped)) ? "DOUBLE" : common;
    }

    /// <summary>Reads each operand once and ignores nulls.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="args">Readers.</param>
    /// <param name="row">Current row.</param>
    /// <param name="greatest">Whether to keep the greater value.</param>
    /// <param name="compare">Value comparison.</param>
    /// <returns>Selected value or null.</returns>
    private static object? Select<T>(List<Func<T, object?>> args, T row, bool greatest, Comparison<object?> compare)
    {
        object? selected = null;
        foreach (var read in args)
        {
            if (read(row) is not { } value)
            {
                continue;
            }

            if (selected is null)
            {
                selected = value;
                continue;
            }

            var pair = Promote(selected, value);
            var order = compare(pair.Left, pair.Right);
            selected = PreferNext(greatest, order) ? pair.Right : pair.Left;
        }

        return selected;
    }

    /// <summary>Chooses whether the next value improves the extremum.</summary>
    /// <param name="greatest">Select maximum.</param>
    /// <param name="order">Comparison of current and next.</param>
    /// <returns>Whether to replace the selected value.</returns>
    private static bool PreferNext(bool greatest, int order) => greatest ? order < 0 : order > 0;

    /// <summary>Finds a compatible comparison domain without text coercion.</summary>
    /// <param name="left">Previous result.</param>
    /// <param name="right">Next operand.</param>
    /// <returns>Promoted pair.</returns>
    private static (object Left, object Right) Promote(object left, object right)
    {
        if (left.GetType() == right.GetType())
        {
            return (left, right);
        }

        if (SqlComparison.IsNumber(left) && SqlComparison.IsNumber(right))
        {
            return Numbers(left, right);
        }

        if (left is DateOnly day && right is DateTime stamp)
        {
            return (day.ToDateTime(TimeOnly.MinValue), stamp);
        }

        return left is DateTime instant && right is DateOnly date
            ? (instant, date.ToDateTime(TimeOnly.MinValue))
            : (left, right);
    }

    /// <summary>Widens mixed numeric types before selecting a result.</summary>
    /// <param name="left">First number.</param>
    /// <param name="right">Second number.</param>
    /// <returns>Common numeric representation.</returns>
    private static (object Left, object Right) Numbers(object left, object right)
    {
        if (Floating(left) || Floating(right))
        {
            return (SqlWideMath.ToDouble(left), SqlWideMath.ToDouble(right));
        }

        if (IsDecimal(left) || IsDecimal(right))
        {
            var (a, aScale) = SqlExactDecimal.Parts(left);
            var (b, bScale) = SqlExactDecimal.Parts(right);
            var scale = Math.Max(aScale, bScale);
            return (SqlExactDecimal.CheckedBox(SqlExactDecimal.Rescale(a, aScale, scale), scale),
                SqlExactDecimal.CheckedBox(SqlExactDecimal.Rescale(b, bScale, scale), scale));
        }

        if (SqlBigNumber.IsExtended(left) || SqlBigNumber.IsExtended(right))
        {
            return (SqlBigNumber.Integer(left), SqlBigNumber.Integer(right));
        }

        return Wide(left) || Wide(right)
            ? ((object)SqlWideMath.Integer(left), (object)SqlWideMath.Integer(right))
            : ((object)Convert.ToInt64(left, CultureInfo.InvariantCulture), (object)Convert.ToInt64(right, CultureInfo.InvariantCulture));
    }

    /// <summary>Identifies both fixed-point numeric representations.</summary>
    /// <param name="value">Operand.</param>
    /// <returns>Whether decimal promotion is required.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool IsDecimal(object value) => value is decimal or ExactDecimal;

    /// <summary>Identifies floating numeric operands.</summary>
    /// <param name="value">Operand.</param>
    /// <returns>Whether floating.</returns>
    private static bool Floating(object value) => value is float or double;

    /// <summary>Identifies integral values needing wide signed storage.</summary>
    /// <param name="value">Operand.</param>
    /// <returns>Whether wide.</returns>
    private static bool Wide(object value) => value is Int128 or ulong;
}
