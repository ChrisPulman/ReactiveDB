// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;

namespace ReactiveDB;

/// <summary>Measures rectangular prefixes of nested SQL lists without materializing their elements.</summary>
internal static class SqlListDimensions
{
    /// <summary>Number of nested lists supported in one path.</summary>
    private const int MaximumRank = 256;

    /// <summary>Computes the one-based lower bound when an axis contains positions.</summary>
    /// <param name="source">Input list.</param>
    /// <param name="dimension">One-based axis.</param>
    /// <returns>One or SQL null.</returns>
    internal static int? Lower(object? source, object? dimension) => Length(source, dimension) > 0 ? 1 : null;

    /// <summary>Computes the last valid one-based position.</summary>
    /// <param name="source">Input list.</param>
    /// <param name="dimension">One-based axis.</param>
    /// <returns>Upper bound or SQL null.</returns>
    internal static int? Upper(object? source, object? dimension) =>
        Length(source, dimension) is > 0 and var count ? count : null;

    /// <summary>Gets the size of a rectangular axis.</summary>
    /// <param name="source">Input list.</param>
    /// <param name="dimension">One-based axis.</param>
    /// <returns>Length or null for an absent or ambiguous axis.</returns>
    internal static int? Length(object? source, object? dimension) =>
        source is null || dimension is null ? null : Extent(SqlList.List(source), SqlDimensionIndex.Parse(dimension), default);

    /// <summary>Counts subscript rows without reading the requested axis's elements.</summary>
    /// <param name="source">Input list.</param>
    /// <param name="dimension">One-based axis.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Number of one-based positions.</returns>
    /// <exception cref="FormatException">The requested axis is missing or inconsistent.</exception>
    internal static int Positions(object? source, object? dimension, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var axis = SqlDimensionIndex.Parse(dimension);
        if (source is null)
        {
            return 0;
        }

        var list = SqlList.List(source);
        return list.Count == 0 ? 0 : Extent(list, axis, token) ?? throw new FormatException("Expected a rectangular list with the requested dimension.");
    }

    /// <summary>Measures all axes of a rectangular list.</summary>
    /// <param name="list">Input list.</param>
    /// <returns>Observed rank or null for inconsistent shapes.</returns>
    internal static int? Rank(IList list)
    {
        Span<int> widths = stackalloc int[MaximumRank];
        widths.Fill(-1);
        var rank = Visit(list, widths, 0, default);
        return rank < 0 ? null : rank;
    }

    /// <summary>Checks each prefix level up to the requested dimension.</summary>
    /// <param name="list">Input list.</param>
    /// <param name="axis">Validated one-based dimension.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Axis length or null if the shape is incompatible.</returns>
    private static int? Extent(IList list, int axis, CancellationToken token)
    {
        if (axis == 1)
        {
            return list.Count;
        }

        Span<int> widths = stackalloc int[MaximumRank];
        widths = widths[..axis];
        widths.Fill(-1);
        return Visit(list, widths, axis, token) == axis ? widths[^1] : null;
    }

    /// <summary>Validates sibling lengths and depths, ignoring null children.</summary>
    /// <param name="list">Current subtree.</param>
    /// <param name="widths">Shared widths starting at the current axis.</param>
    /// <param name="remaining">Remaining levels, or zero to determine the full rank.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Observed rank, or minus one for a ragged subtree.</returns>
    /// <exception cref="FormatException">Nesting limit exceeded.</exception>
    private static int Visit(IList list, Span<int> widths, int remaining, CancellationToken token)
    {
        if (widths.IsEmpty)
        {
            throw new FormatException("List rank exceeds 256.");
        }

        var count = list.Count;
        if (widths[0] >= 0 && widths[0] != count)
        {
            return -1;
        }

        widths[0] = count;
        return remaining == 1 ? 1 : Children(list, widths[1..], remaining, token);
    }

    /// <summary>Checks that all non-null children share one rank.</summary>
    /// <param name="list">Parent list.</param>
    /// <param name="widths">Remaining shape.</param>
    /// <param name="remaining">Maximum traversal depth or zero for full traversal.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Rank including the parent, or minus one on mismatch.</returns>
    private static int Children(IList list, Span<int> widths, int remaining, CancellationToken token)
    {
        var rank = 0;
        for (var i = 0; i < list.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            if (list[i] is not { } item)
            {
                continue;
            }

            var child = item is IList nested and not byte[] ? Visit(nested, widths, remaining - 1, token) : 0;
            if (child < 0 || (rank != 0 && child + 1 != rank))
            {
                return -1;
            }

            rank = child + 1;
        }

        return Math.Max(1, rank);
    }
}
