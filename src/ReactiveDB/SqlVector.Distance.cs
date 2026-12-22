// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;

namespace ReactiveDB;

/// <summary>Computes Euclidean distances without squaring extreme magnitudes directly.</summary>
internal static partial class SqlVector
{
    /// <summary>Computes Euclidean distance with a scaled fallback for extreme components.</summary>
    /// <param name="a">First vector.</param>
    /// <param name="b">Second vector of the same length.</param>
    /// <returns>The distance, preserving IEEE infinity and NaN propagation.</returns>
    /// <exception cref="FormatException">A vector component is null.</exception>
    internal static double Distance(IList a, IList b)
    {
        var sum = 0D;
        for (var index = 0; index < a.Count; index++)
        {
            var delta = Number(a[index]) - Number(b[index]);
            sum += delta * delta;
        }

        return double.IsNormal(sum) ? Math.Sqrt(sum) : ScaledDistance(a, b);
    }

    /// <summary>Normalizes deltas before squaring so finite norms retain their full exponent range.</summary>
    /// <param name="a">First vector.</param>
    /// <param name="b">Second vector.</param>
    /// <returns>The scaled distance or the propagated nonfinite scale.</returns>
    private static double ScaledDistance(IList a, IList b)
    {
        var scale = 0D;
        for (var index = 0; index < a.Count; index++)
        {
            scale = Math.Max(scale, Math.Abs(Number(a[index]) - Number(b[index])));
        }

        if (scale == 0D || !double.IsFinite(scale))
        {
            return scale;
        }

        var sum = 0D;
        for (var index = 0; index < a.Count; index++)
        {
            var delta = (Number(a[index]) - Number(b[index])) / scale;
            sum += delta * delta;
        }

        return scale * Math.Sqrt(sum);
    }
}
