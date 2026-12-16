// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Globalization;

namespace ReactiveDB;

/// <summary>Computes numeric vector metrics without intermediate arrays.</summary>
internal static class SqlVector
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

    /// <summary>Computes the oriented cross product of three-component vectors.</summary>
    /// <param name="left">First vector.</param>
    /// <param name="right">Second vector.</param>
    /// <returns>Read-only result, or SQL null.</returns>
    /// <exception cref="FormatException">Invalid vector size or component.</exception>
    internal static object? Cross(object? left, object? right)
    {
        if (left is null || right is null)
        {
            return null;
        }

        const int dimensions = 3;
        const int last = 2;
        var a = SqlList.List(left);
        var b = SqlList.List(right);
        if (a.Count != dimensions || b.Count != dimensions)
        {
            throw new FormatException("Cross products require three components.");
        }

        var ax = Number(a[0]);
        var ay = Number(a[1]);
        var az = Number(a[last]);
        var bx = Number(b[0]);
        var by = Number(b[1]);
        var bz = Number(b[last]);
        return Array.AsReadOnly<object?>([(ay * bz) - (az * by), (az * bx) - (ax * bz), (ax * by) - (ay * bx)]);
    }

    /// <summary>Euclidean distance.</summary>
    /// <param name="a">First vector.</param>
    /// <param name="b">Second vector.</param>
    /// <returns>Metric value.</returns>
    internal static double Distance(IList a, IList b)
    {
        var sum = 0D;
        for (var i = 0; i < a.Count; i++)
        {
            var delta = Number(a[i]) - Number(b[i]);
            sum += delta * delta;
        }

        return Math.Sqrt(sum);
    }

    /// <summary>Inner product.</summary>
    /// <param name="a">First vector.</param>
    /// <param name="b">Second vector.</param>
    /// <returns>Metric value.</returns>
    internal static double Dot(IList a, IList b)
    {
        var sum = 0D;
        for (var i = 0; i < a.Count; i++)
        {
            sum += Number(a[i]) * Number(b[i]);
        }

        return sum;
    }

    /// <summary>Cosine similarity.</summary>
    /// <param name="a">First vector.</param>
    /// <param name="b">Second vector.</param>
    /// <returns>Metric value.</returns>
    internal static double Similarity(IList a, IList b)
    {
        var left = 0D;
        var right = 0D;
        var dot = 0D;
        for (var i = 0; i < a.Count; i++)
        {
            var x = Number(a[i]);
            var y = Number(b[i]);
            left += x * x;
            right += y * y;
            dot += x * y;
        }

        var product = left * right;
        return double.IsNormal(product) ? Math.Clamp(dot / Math.Sqrt(product), -1, 1) : Scaled(a, b);
    }

    /// <summary>Cosine similarity with independent scaling for extreme magnitudes.</summary>
    /// <param name="a">First vector.</param>
    /// <param name="b">Second vector.</param>
    /// <returns>Metric value.</returns>
    private static double Scaled(IList a, IList b)
    {
        var leftScale = Magnitude(a);
        var rightScale = Magnitude(b);
        var left = 0D;
        var right = 0D;
        var dot = 0D;
        for (var i = 0; i < a.Count; i++)
        {
            var x = Number(a[i]) / leftScale;
            var y = Number(b[i]) / rightScale;
            left += x * x;
            right += y * y;
            dot += x * y;
        }

        return Math.Clamp(dot / Math.Sqrt(left * right), -1, 1);
    }

    /// <summary>Finds a scale that keeps squared values in range.</summary>
    /// <param name="items">Vector elements.</param>
    /// <returns>Largest absolute component.</returns>
    private static double Magnitude(IList items)
    {
        var scale = 0D;
        for (var i = 0; i < items.Count; i++)
        {
            scale = Math.Max(scale, Math.Abs(Number(items[i])));
        }

        return scale;
    }

    /// <summary>Validates an individual component.</summary>
    /// <param name="value">Element.</param>
    /// <returns>Numeric value.</returns>
    /// <exception cref="FormatException">Null component.</exception>
    private static double Number(object? value) => value is null
        ? throw new FormatException("Vector elements cannot be null.")
        : Convert.ToDouble(value, CultureInfo.InvariantCulture);
}
