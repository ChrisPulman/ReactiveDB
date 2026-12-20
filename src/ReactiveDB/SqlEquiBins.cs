// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.ObjectModel;
using System.Globalization;
using System.Numerics;

namespace ReactiveDB;

/// <summary>Produces equal width histogram boundaries.</summary>
internal static class SqlEquiBins
{
    /// <summary>Required arguments.</summary>
    private const int RequiredArguments = 3;

    /// <summary>Optional arguments.</summary>
    private const int OptionalArguments = 4;

    /// <summary>Maximum requested bins.</summary>
    private const int MaximumBins = 1_000_000;

    /// <summary>Binds numeric and temporal histogram boundaries.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="args">Argument readers.</param>
    /// <returns>Boundary reader.</returns>
    /// <exception cref="FormatException">Invalid arity.</exception>
    internal static Func<T, object?> Bind<T>(List<Func<T, object?>> args)
    {
        if (args.Count is not (RequiredArguments or OptionalArguments))
        {
            throw new FormatException("EQUI_WIDTH_BINS requires three or four arguments.");
        }

        var minimum = args[0];
        var maximum = args[1];
        var count = args[2];
        var nice = args.Count == OptionalArguments ? args[RequiredArguments] : (Func<T, object?>)(static _ => false);
        return row => Evaluate(minimum(row), maximum(row), count(row), nice(row));
    }

    /// <summary>Evaluates arguments without materializing an argument array.</summary>
    /// <param name="minimum">Lower bound.</param>
    /// <param name="maximum">Upper bound.</param>
    /// <param name="bins">Requested count.</param>
    /// <param name="rounding">Nice rounding flag.</param>
    /// <returns>Ascending boundaries.</returns>
    /// <exception cref="FormatException">Invalid bounds or count.</exception>
    private static ReadOnlyCollection<object?>? Evaluate(object? minimum, object? maximum, object? bins, object? rounding)
    {
        if (minimum is null || maximum is null || bins is null || rounding is null)
        {
            return null;
        }

        var count = Wide(bins)
            ? SqlBigNumber.RequireInteger(bins)
            : new BigInteger(Convert.ToInt64(bins, CultureInfo.InvariantCulture));
        if (count <= 0 || count > MaximumBins)
        {
            throw new FormatException("Invalid histogram bin count.");
        }

        var nice = Convert.ToBoolean(rounding, CultureInfo.InvariantCulture);
        return SqlTemporalBins.Supports(minimum) || SqlTemporalBins.Supports(maximum)
            ? SqlTemporalBins.Create(minimum, maximum, (int)count, nice)
            : Numeric(minimum, maximum, (int)count, nice);
    }

    /// <summary>Chooses the numeric interpolation domain.</summary>
    /// <param name="minimum">Lower bound.</param>
    /// <param name="maximum">Upper bound.</param>
    /// <param name="count">Requested count.</param>
    /// <param name="nice">Round boundaries.</param>
    /// <returns>Ascending boundaries.</returns>
    private static ReadOnlyCollection<object?> Numeric(object minimum, object maximum, int count, bool nice)
    {
        if (!SqlBigNumber.IsInteger(minimum) || !SqlBigNumber.IsInteger(maximum))
        {
            return SqlEquiDouble.Create(SqlWideMath.ToDouble(minimum), SqlWideMath.ToDouble(maximum), count, nice);
        }

        return Wide(minimum) || Wide(maximum)
            ? SqlEquiBigInteger.Create(SqlBigNumber.RequireInteger(minimum), SqlBigNumber.RequireInteger(maximum), count, nice)
            : SqlEquiInteger.Create(Convert.ToInt64(minimum, CultureInfo.InvariantCulture), Convert.ToInt64(maximum, CultureInfo.InvariantCulture), count, nice);
    }

    /// <summary>Identifies integers requiring the arbitrary precision interpolation domain.</summary>
    /// <param name="value">Input scalar.</param>
    /// <returns>Whether wide interpolation is required.</returns>
    private static bool Wide(object value) => value is ulong or Int128 or UInt128 or BigInteger;
}
