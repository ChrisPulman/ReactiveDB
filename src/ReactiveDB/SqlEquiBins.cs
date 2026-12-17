// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB;

/// <summary>Produces equal width histogram boundaries.</summary>
internal static class SqlEquiBins
{
    /// <summary>Required arguments.</summary>
    private const int RequiredArguments = 3;

    /// <summary>Optional arguments.</summary>
    private const int OptionalArguments = 4;

    /// <summary>Maximum allocation.</summary>
    private const int MaximumBins = 1_000_000;

    /// <summary>Decimal scale.</summary>
    private const double DecimalBase = 10;

    /// <summary>Small step threshold.</summary>
    private const double SmallThreshold = 1.5;

    /// <summary>Middle step threshold.</summary>
    private const double MiddleThreshold = 3;

    /// <summary>Large step threshold.</summary>
    private const double LargeThreshold = 7;

    /// <summary>Binds numeric histogram boundaries.</summary>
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

        return row =>
        {
            var values = new object?[args.Count];
            for (var i = 0; i < args.Count; i++)
            {
                values[i] = args[i](row);
            }

            return Evaluate(values);
        };
    }

    /// <summary>Evaluates bound values.</summary>
    /// <param name="values">Values.</param>
    /// <returns>Boundaries.</returns>
    /// <exception cref="FormatException">Invalid bounds.</exception>
    /// <exception cref="OverflowException">Too many bins.</exception>
    private static System.Collections.ObjectModel.ReadOnlyCollection<object?>? Evaluate(object?[] values)
    {
        if (Array.Exists(values, static value => value is null))
        {
            return null;
        }

        var min = Convert.ToDouble(values[0], CultureInfo.InvariantCulture);
        var max = Convert.ToDouble(values[1], CultureInfo.InvariantCulture);
        var count = Convert.ToInt32(values[2], CultureInfo.InvariantCulture);
        if (Invalid(min, max, count))
        {
            throw new FormatException("Invalid histogram bounds or bin count.");
        }

        if (min.CompareTo(max) is 0)
        {
            return Array.AsReadOnly<object?>([max]);
        }

        var step = (max - min) / count;
        if (values.Length == 4 && Convert.ToBoolean(values[3], CultureInfo.InvariantCulture))
        {
            step = NiceStep(step);
            min = Math.Floor(min / step) * step;
            max = Math.Ceiling(max / step) * step;
            count = checked((int)Math.Round((max - min) / step));
        }

        var result = new object?[count];
        for (var i = 0; i < count; i++)
        {
            result[i] = i == count - 1 ? max : min + (step * (i + 1));
        }

        return Array.AsReadOnly(result);
    }

    /// <summary>Validates bounds.</summary>
    /// <param name="min">Minimum.</param>
    /// <param name="max">Maximum.</param>
    /// <param name="count">Count.</param>
    /// <returns>Whether invalid.</returns>
    private static bool Invalid(double min, double max, int count) => !double.IsFinite(min) || !double.IsFinite(max) || min > max || count <= 0 || count > MaximumBins;

    /// <summary>Rounds the width.</summary>
    /// <param name="step">Width.</param>
    /// <returns>Rounded width.</returns>
    private static double NiceStep(double step)
    {
        const double two = 2;
        const double five = 5;
        var scale = Math.Pow(DecimalBase, Math.Floor(Math.Log10(step)));
        var fraction = step / scale;
        if (fraction < SmallThreshold)
        {
            return scale;
        }

        if (fraction < MiddleThreshold)
        {
            return two * scale;
        }

        return (fraction < LargeThreshold ? five : DecimalBase) * scale;
    }
}
