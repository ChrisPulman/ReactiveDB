// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB;

/// <summary>Linear interpolation over partition samples.</summary>
/// <typeparam name="T">Source row.</typeparam>
internal static class SqlFill<T>
{
    /// <summary>Binds the value and single coordinate expression.</summary>
    /// <param name="name">Output alias.</param>
    /// <param name="arguments">Call arguments.</param>
    /// <param name="order">Window ordering.</param>
    /// <param name="columns">Source accessors.</param>
    /// <param name="outer">Outer scope.</param>
    /// <returns>Bound interpolation.</returns>
    /// <exception cref="FormatException">Invalid arity or ordering.</exception>
    internal static SqlWindowCall<T> Bind(string name, string arguments, SqlOrderedValues<T>.Term[] order, Dictionary<string, Func<T, object?>> columns, SqlCorrelation? outer)
    {
        var ordering = SqlGrammar.SplitOrdering(ref arguments);
        var terms = ordering is null ? order : SqlOrderedValues<T>.Bind(ordering, columns, string.Empty, false, outer: outer);
        if (terms.Length != 1 || SqlGrammar.Split(arguments).Length != 1)
        {
            throw new FormatException("FILL requires one value and one ordering key.");
        }

        var value = new SqlExpression<T>(arguments, columns) { Outer = outer }.Bind();
        return new(name, frame => Evaluate(frame, value, terms[0].Read!));
    }

    /// <summary>Fills a missing sample using the closest distinct coordinates.</summary>
    /// <param name="frame">Partition position.</param>
    /// <param name="value">Sample reader.</param>
    /// <param name="order">Coordinate reader.</param>
    /// <returns>The original or interpolated value.</returns>
    internal static object? Evaluate(in SqlWindowCall<T>.Frame frame, Func<T, object?> value, Func<T, object?> order)
    {
        var original = value(frame.At(frame.Position));
        if (original is not null)
        {
            return original;
        }

        var coordinate = order(frame.At(frame.Position));
        if (coordinate is null)
        {
            return null;
        }

        var x = Coordinate(coordinate);
        var left = Find(frame, value, order, x, true);
        var right = Find(frame, value, order, x, false);
        if (left.Value is null)
        {
            left = right;
            right = Find(frame, value, order, right.X, false);
        }
        else if (right.Value is null)
        {
            right = left;
            left = Find(frame, value, order, left.X, true, left.X);
        }

        if (left.Value is null || right.Value is null)
        {
            return null;
        }

        var y = Convert.ToDecimal(left.Value, CultureInfo.InvariantCulture);
        var result = y + ((Convert.ToDecimal(right.Value, CultureInfo.InvariantCulture) - y) * ((x - left.X) / (right.X - left.X)));
        return Convert.ChangeType(result, left.Value.GetType(), CultureInfo.InvariantCulture);
    }

    /// <summary>Finds a nearest non-null anchor without allocating partition buffers.</summary>
    /// <param name="frame">Current partition.</param>
    /// <param name="value">Sample reader.</param>
    /// <param name="order">Coordinate reader.</param>
    /// <param name="x">Search boundary.</param>
    /// <param name="before">Whether to search at or below the boundary.</param>
    /// <param name="excluded">Coordinate excluded for extrapolation.</param>
    /// <returns>The nearest sample, if any.</returns>
    private static (decimal X, object? Value) Find(in SqlWindowCall<T>.Frame frame, Func<T, object?> value, Func<T, object?> order, decimal x, bool before, decimal? excluded = null)
    {
        var best = before ? decimal.MinValue : decimal.MaxValue;
        object? result = null;
        for (var i = frame.Start; i < frame.End; i++)
        {
            var row = frame.At(i);
            if (value(row) is not { } sample || order(row) is not { } key)
            {
                continue;
            }

            var coordinate = Coordinate(key);
            if (coordinate == excluded)
            {
                continue;
            }

            var selected = Closer(coordinate, x, best, before);
            if (!selected)
            {
                continue;
            }

            best = coordinate;
            result = sample;
        }

        return (best, result);
    }

    /// <summary>Compares a candidate against the current nearest anchor.</summary>
    /// <param name="candidate">Candidate coordinate.</param>
    /// <param name="boundary">Search coordinate.</param>
    /// <param name="best">Current closest coordinate.</param>
    /// <param name="before">Search direction.</param>
    /// <returns>Whether the candidate is closer.</returns>
    private static bool Closer(decimal candidate, decimal boundary, decimal best, bool before) =>
        before ? candidate <= boundary && candidate > best : candidate > boundary && candidate < best;

    /// <summary>Preserves integral precision and temporal coordinate differences.</summary>
    /// <param name="value">Coordinate.</param>
    /// <returns>Arithmetic coordinate.</returns>
    private static decimal Coordinate(object value) => value switch
    {
        DateTime date => date.Ticks,
        DateTimeOffset date => date.UtcTicks,
        DateOnly date => date.DayNumber,
        _ => Convert.ToDecimal(value, CultureInfo.InvariantCulture),
    };
}
