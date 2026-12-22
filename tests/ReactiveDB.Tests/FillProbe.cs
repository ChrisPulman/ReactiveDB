// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.Tests;

/// <summary>Evaluates fill interpolation over a supplied test partition.</summary>
internal static class FillProbe
{
    /// <summary>Interpolates halfway between two samples.</summary>
    /// <param name="a">First sample.</param>
    /// <param name="b">Last sample.</param>
    /// <returns>The interpolated sample.</returns>
    internal static object? Mid(object a, object b)
    {
        const int last = 2;
        return At([0, 1, last], [a, null, b], 1);
    }

    /// <summary>Evaluates fill at a position in the supplied partition.</summary>
    /// <param name="axis">Coordinates in partition order.</param>
    /// <param name="samples">Samples in partition order.</param>
    /// <param name="position">Position to evaluate.</param>
    /// <returns>The original or interpolated sample.</returns>
    internal static object? At(object?[] axis, object?[] samples, int position)
    {
        var rows = new List<(object? X, object? Y)>(axis.Length);
        var indices = new int[axis.Length];
        for (var i = 0; i < axis.Length; i++)
        {
            rows.Add((axis[i], samples[i]));
            indices[i] = i;
        }

        var frame = new SqlWindowCall<(object? X, object? Y)>.Frame(rows, indices, 0, rows.Count, position, position + 1, position, 1, 0, rows.Count, default);
        return new SqlFillIndex<(object? X, object? Y)>(static row => row.Y, static row => row.X, CancellationToken.None).Evaluate(frame);
    }
}
