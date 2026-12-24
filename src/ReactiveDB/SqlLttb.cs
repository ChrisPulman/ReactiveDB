// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB;

/// <summary>Collects numeric pairs and samples their largest triangles.</summary>
internal sealed class SqlLttb
{
    /// <summary>Minimum sample count preserving endpoints and an interior point.</summary>
    internal const int Minimum = 3;

    /// <summary>Endpoint count.</summary>
    private const int Endpoints = 2;

    /// <summary>Original pairs in encounter order.</summary>
    private readonly List<(object X, object Y, double Horizontal, double Vertical)> _points = [];

    /// <summary>Validates the constant sample count.</summary>
    /// <param name="expression">Count literal.</param>
    /// <returns>Positive count.</returns>
    /// <exception cref="FormatException">Count is not an integer of at least three.</exception>
    internal static int BindCount(string expression) =>
        int.TryParse(expression, NumberStyles.Integer, CultureInfo.InvariantCulture, out var count) && count >= Minimum
            ? count
            : throw new FormatException("LTTB requires a constant integer count of at least three.");

    /// <summary>Collects a finite pair, skipping SQL null pairs.</summary>
    /// <param name="x">Horizontal coordinate.</param>
    /// <param name="y">Vertical coordinate.</param>
    /// <param name="budget">Shared retained point counter.</param>
    /// <exception cref="FormatException">Coordinates must be finite numbers.</exception>
    internal void Add(object? x, object? y, SqlReductionBudget? budget = null)
    {
        if (x is null || y is null)
        {
            return;
        }

        if (!SqlComparison.IsNumber(x) || !SqlComparison.IsNumber(y))
        {
            throw new FormatException("LTTB coordinates must be numeric.");
        }

        var horizontal = SqlWideMath.ToDouble(x);
        var vertical = SqlWideMath.ToDouble(y);
        if (!double.IsFinite(horizontal) || !double.IsFinite(vertical))
        {
            throw new FormatException("LTTB coordinates must be finite.");
        }

        budget?.Reserve();
        _points.Add((x, y, horizontal, vertical));
    }

    /// <summary>Samples stable ascending x order, retaining the first point on area ties.</summary>
    /// <param name="count">Validated target size.</param>
    /// <param name="token">Sampling cancellation.</param>
    /// <returns>List of original coordinate structs.</returns>
    internal List<Dictionary<string, object?>> Result(int count, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var points = Ordered(token, out var scaleX, out var scaleY);
        List<Dictionary<string, object?>> result = [];
        if (count >= points.Length)
        {
            foreach (var point in points)
            {
                token.ThrowIfCancellationRequested();
                result.Add(new() { ["x"] = point.X, ["y"] = point.Y });
            }

            return result;
        }

        // Scaling each axis independently preserves triangle rankings without overflow.
        var width = (double)(points.Length - Endpoints) / (count - Endpoints);
        var selected = 0;
        result.Add(new() { ["x"] = points[0].X, ["y"] = points[0].Y });
        for (var bucket = 0; bucket < count - Endpoints; bucket++)
        {
            token.ThrowIfCancellationRequested();
            var averageStart = (int)Math.Floor((bucket + 1) * width) + 1;
            var averageEnd = Math.Min((int)Math.Floor((bucket + Endpoints) * width) + 1, points.Length);
            var averageX = 0D;
            var averageY = 0D;
            var averageCount = averageEnd - averageStart;
            for (var index = averageStart; index < averageEnd; index++)
            {
                token.ThrowIfCancellationRequested();
                averageX += (points[index].Horizontal / scaleX) / averageCount;
                averageY += (points[index].Vertical / scaleY) / averageCount;
            }

            var start = (int)Math.Floor(bucket * width) + 1;
            var end = (int)Math.Floor((bucket + 1) * width) + 1;
            var anchorX = points[selected].Horizontal / scaleX;
            var anchorY = points[selected].Vertical / scaleY;
            var largest = -1D;
            var next = start;
            for (var index = start; index < end; index++)
            {
                token.ThrowIfCancellationRequested();
                var area = Math.Abs(((anchorX - averageX) * ((points[index].Vertical / scaleY) - anchorY))
                    - ((anchorX - (points[index].Horizontal / scaleX)) * (averageY - anchorY)));
                if (area <= largest)
                {
                    continue;
                }

                largest = area;
                next = index;
            }

            selected = next;
            result.Add(new() { ["x"] = points[selected].X, ["y"] = points[selected].Y });
        }

        result.Add(new() { ["x"] = points[^1].X, ["y"] = points[^1].Y });
        return result;
    }

    /// <summary>Sorts points stably and discovers independent axis scales.</summary>
    /// <param name="token">Cancellation.</param>
    /// <param name="scaleX">Horizontal scale.</param>
    /// <param name="scaleY">Vertical scale.</param>
    /// <returns>Sorted original pairs.</returns>
    private (object X, object Y, double Horizontal, double Vertical, int Index)[] Ordered(CancellationToken token, out double scaleX, out double scaleY)
    {
        var ordered = new List<(object X, object Y, double Horizontal, double Vertical, int Index)>();
        scaleX = double.Epsilon;
        scaleY = double.Epsilon;
        for (var index = 0; index < _points.Count; index++)
        {
            token.ThrowIfCancellationRequested();
            var point = _points[index];
            ordered.Add((point.X, point.Y, point.Horizontal, point.Vertical, index));
            scaleX = Math.Max(scaleX, Math.Abs(point.Horizontal));
            scaleY = Math.Max(scaleY, Math.Abs(point.Vertical));
        }

        ordered.Sort(static (left, right) =>
        {
            var comparison = SqlComparison.Values(left.X, right.X);
            return comparison == 0 ? left.Index.CompareTo(right.Index) : comparison;
        });
        return ordered.ToArray();
    }
}
