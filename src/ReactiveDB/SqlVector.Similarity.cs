// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;

namespace ReactiveDB;

/// <summary>Computes numeric vector metrics without intermediate arrays.</summary>
internal static partial class SqlVector
{
    /// <summary>Computes cosine similarity, scaling when an intermediate loses range.</summary>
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
        return double.IsNormal(left) && double.IsNormal(right) && double.IsNormal(product)
            ? Math.Clamp(dot / Math.Sqrt(product), -1, 1)
            : Scaled(a, b);
    }

    /// <summary>Computes cosine similarity after independently scaling both vectors.</summary>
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

    /// <summary>Finds the largest absolute component in a vector.</summary>
    /// <param name="items">Vector elements.</param>
    /// <returns>Maximum magnitude.</returns>
    private static double Magnitude(IList items)
    {
        var scale = 0D;
        for (var i = 0; i < items.Count; i++)
        {
            scale = Math.Max(scale, Math.Abs(Number(items[i])));
        }

        return scale;
    }
}
