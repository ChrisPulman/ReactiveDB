// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Globalization;

namespace ReactiveDB;

/// <summary>Compares group keys component by component, treating nulls as peers.</summary>
internal sealed class SqlKeyComparer : IEqualityComparer<object?[]>
{
    /// <summary>Bound recursion for mapped lists, which may contain cycles.</summary>
    private const int MaximumDepth = 64;

    /// <summary>Gets the shared stateless comparer.</summary>
    internal static SqlKeyComparer Instance { get; } = new();

    /// <inheritdoc/>
    public bool Equals(object?[]? x, object?[]? y)
    {
        // A bound key always has the same number of slots.
        for (var i = 0; i < x!.Length; i++)
        {
            if (!Equal(x[i], y![i], 0))
            {
                return false;
            }
        }

        return true;
    }

    /// <inheritdoc/>
    public int GetHashCode(object?[] obj)
    {
        HashCode hash = default;
        foreach (var value in obj)
        {
            hash.Add(Hash(value, 0));
        }

        return hash.ToHashCode();
    }

    /// <summary>Rejects cyclic or excessively nested list keys.</summary>
    /// <param name="depth">Nesting depth.</param>
    /// <exception cref="InvalidOperationException">List nesting exceeded the supported depth.</exception>
    internal static void CheckDepth(int depth)
    {
        if (depth >= MaximumDepth)
        {
            throw new InvalidOperationException("SQL group keys support up to 64 nested lists.");
        }
    }

    /// <summary>Compares nested SQL lists and normalizes numeric types.</summary>
    /// <param name="left">First value.</param>
    /// <param name="right">Second value.</param>
    /// <param name="depth">Current list nesting.</param>
    /// <returns>Whether both values belong to the same group.</returns>
    internal static bool Equal(object? left, object? right, int depth)
    {
        if (left is not IList first || left is byte[] || right is not IList second || right is byte[])
        {
            return SqlComparison.IsNumber(left) && SqlComparison.IsNumber(right) ? SqlComparison.Compare(left, right) == 0 : object.Equals(left, right);
        }

        CheckDepth(depth);
        var common = Math.Min(first.Count, second.Count);
        for (var i = 0; i < common; i++)
        {
            if (!Equal(first[i], second[i], depth + 1))
            {
                return false;
            }
        }

        return first.Count == second.Count;
    }

    /// <summary>Hashes nested list contents using the same scalar domain as joins.</summary>
    /// <param name="value">Group component.</param>
    /// <param name="depth">Current list nesting.</param>
    /// <returns>Content hash.</returns>
    internal static int Hash(object? value, int depth)
    {
        if (value is not IList list || value is byte[])
        {
            return value is Int128 wide ? SqlWideMath.Hash(wide) : NumericHash(value);
        }

        CheckDepth(depth);
        HashCode hash = default;
        for (var i = 0; i < list.Count; i++)
        {
            hash.Add(Hash(list[i], depth + 1));
        }

        return hash.ToHashCode();
    }

    /// <summary>Hashes ordinary numeric and scalar values.</summary>
    /// <param name="value">Scalar.</param>
    /// <returns>Hash.</returns>
    private static int NumericHash(object? value) =>
        SqlComparison.IsNumber(value) ? Convert.ToDecimal(value, CultureInfo.InvariantCulture).GetHashCode() : value?.GetHashCode() ?? 0;
}
