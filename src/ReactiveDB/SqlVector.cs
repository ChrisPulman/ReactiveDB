// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;

namespace ReactiveDB;

/// <summary>Computes numeric vector metrics without intermediate arrays.</summary>
internal static partial class SqlVector
{
    /// <summary>Checks vector dimensions and applies a metric.</summary>
    /// <param name="left">First operand.</param>
    /// <param name="right">Second operand.</param>
    /// <param name="metric">Distance or similarity function.</param>
    /// <returns>Metric or null.</returns>
    /// <exception cref="FormatException">Mismatched lengths.</exception>
    internal static object? Evaluate(object? left, object? right, Func<IList, IList, double> metric)
    {
        if (left is null || right is null)
        {
            return null;
        }

        var a = SqlList.List(left);
        var b = SqlList.List(right);
        return a.Count == b.Count ? metric(a, b) : throw new FormatException("Vectors must have equal lengths.");
    }

    /// <summary>Validates an individual component.</summary>
    /// <param name="value">Element.</param>
    /// <returns>Numeric value.</returns>
    /// <exception cref="FormatException">Null component.</exception>
    private static double Number(object? value) => value switch
    {
        double number => number,
        null => throw new FormatException("Vector elements cannot be null."),
        _ => SqlWideMath.ToDouble(value),
    };
}
