// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Resolves both endpoints against the current input row before crossing any peers.</summary>
/// <typeparam name="T">Source row.</typeparam>
internal sealed class SqlWindowDistances<T>
{
    /// <summary>Frame unit, directions and fixed endpoints.</summary>
    private readonly SqlWindowBounds _bounds;

    /// <summary>Optional start expression.</summary>
    private readonly Func<T, object?>? _lower;

    /// <summary>Optional end expression.</summary>
    private readonly Func<T, object?>? _upper;

    /// <summary>Initializes a new instance of the <see cref="SqlWindowDistances{T}"/> class.</summary>
    /// <param name="bounds">Parsed frame.</param>
    /// <param name="columns">Input readers.</param>
    /// <param name="outer">Enclosing scope.</param>
    internal SqlWindowDistances(in SqlWindowBounds bounds, Dictionary<string, Func<T, object?>> columns, SqlCorrelation? outer)
    {
        _bounds = bounds;
        if (bounds.LowerExpression is { } lower)
        {
            _lower = new SqlExpression<T>(lower, columns) { Outer = outer }.Bind();
        }

        if (bounds.UpperExpression is { } upper)
        {
            _upper = new SqlExpression<T>(upper, columns) { Outer = outer }.Bind();
        }
    }

    /// <summary>Evaluates each expression once per row.</summary>
    /// <param name="row">Current source row.</param>
    /// <returns>Signed displacements in sort order.</returns>
    internal (SqlFrameDistance Lower, SqlFrameDistance Upper) Read(T row) =>
        (_lower is null ? new(_bounds.Lower, _bounds.LowerInterval) : Distance(_lower(row), _bounds.Lower),
         _upper is null ? new(_bounds.Upper, _bounds.UpperInterval) : Distance(_upper(row), _bounds.Upper));

    /// <summary>Checks distances without rounding fractional row counts.</summary>
    /// <param name="value">Evaluated distance.</param>
    /// <param name="direction">Preceding or following.</param>
    /// <returns>Validated displacement.</returns>
    /// <exception cref="FormatException">Unsupported distance or unit.</exception>
    private SqlFrameDistance Distance(object? value, long direction)
    {
        if (_bounds.Rows || _bounds.Groups)
        {
            return new(direction * SqlWindowOffset.Read(value), null);
        }

        if (value is Interval interval && interval.Magnitude >= 0)
        {
            return new(direction, interval);
        }

        if (value is null || !SqlComparison.IsNumber(value))
        {
            throw new FormatException("Expected a numeric or nonnegative interval RANGE distance.");
        }

        var amount = SqlWideMath.ToDecimal(value);
        if (amount is < 0 or > int.MaxValue)
        {
            throw new FormatException("RANGE distance must be nonnegative and within the supported limit.");
        }

        return new(amount * direction, null);
    }
}
