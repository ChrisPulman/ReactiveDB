// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Looks up DOUBLE membership using SQL decimal-normalized numeric equality.</summary>
internal sealed class SqlDoubleMembership
{
    /// <summary>Finite literals in the decimal comparison domain.</summary>
    private readonly HashSet<decimal> _decimal = [];

    /// <summary>Floating literals outside decimal bounds, including infinities and NaN.</summary>
    private readonly HashSet<double> _floating = [];

    /// <summary>Adds a supported numeric literal to its SQL comparison domain.</summary>
    /// <param name="numeric">An integer, decimal, or double literal.</param>
    /// <exception cref="ArgumentException">The literal is not a supported numeric type.</exception>
    internal void Add(object numeric)
    {
        switch (numeric)
        {
            case int integer:
            {
                _ = _decimal.Add(integer);
                break;
            }

            case long integer:
            {
                _ = _decimal.Add(integer);
                break;
            }

            case decimal exact:
            {
                _ = _decimal.Add(exact);
                break;
            }

            case double real:
            {
                if (Outside(real) || double.IsNaN(real) || SqlNumericKeys.Tiny(real))
                {
                    _ = _floating.Add(real);
                }
                else
                {
                    _ = _decimal.Add((decimal)real);
                }

                break;
            }

            default:
                throw new ArgumentException("DOUBLE membership requires an integer, decimal, or double literal.", nameof(numeric));
        }
    }

    /// <summary>Tests a nonnull DOUBLE lane without boxing or allocating.</summary>
    /// <param name="value">Stored DOUBLE value.</param>
    /// <returns>Whether a numeric literal compares equal in SQL.</returns>
    internal bool Contains(double value) => Outside(value) || double.IsNaN(value) || SqlNumericKeys.Tiny(value)
        ? _floating.Contains(value)
        : _decimal.Contains((decimal)value);

    /// <summary>Identifies floating values whose SQL equality uses binary comparison.</summary>
    /// <param name="value">Floating value.</param>
    /// <returns>Whether the value reaches or exceeds rounded decimal bounds.</returns>
    private static bool Outside(double value) => value <= (double)decimal.MinValue || value >= (double)decimal.MaxValue;
}
