// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Looks up DOUBLE membership using exact SQL numeric equality.</summary>
internal sealed class SqlDoubleMembership
{
    /// <summary>Values that equal a literal. Double equality joins both zeros and all NaN values.</summary>
    private readonly HashSet<double> _values = [];

    /// <summary>Adds the double that equals a numeric literal, when one exists.</summary>
    /// <param name="numeric">An integer, decimal, or double literal.</param>
    /// <exception cref="ArgumentException">The literal is not a supported numeric type.</exception>
    internal void Add(object numeric)
    {
        if (numeric is not (int or long or decimal or double))
        {
            throw new ArgumentException("DOUBLE membership requires an integer, decimal, or double literal.", nameof(numeric));
        }

        var (target, order) = SqlRealNumber.Locate(numeric);
        if (order == 0)
        {
            _ = _values.Add(target);
        }
    }

    /// <summary>Tests a nonnull DOUBLE lane without boxing or allocating.</summary>
    /// <param name="value">Stored DOUBLE value.</param>
    /// <returns>Whether a numeric literal compares equal in SQL.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal bool Contains(double value) => _values.Contains(value);
}
