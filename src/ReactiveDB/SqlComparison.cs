// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB;

/// <summary>Shared SQL ordering and equality semantics for projections, predicates and sort keys.</summary>
internal static class SqlComparison
{
    /// <summary>Shared comparison delegate for SQL predicates, ordering and reductions.</summary>
    internal static readonly Comparison<object?> Values = Compare;

    /// <summary>Shared boxed predicate results indexed by truth value.</summary>
    private static readonly object[] BooleanValues = [false, true];

    /// <summary>Returns the shared scalar representation of a three-valued predicate.</summary>
    /// <param name="value">Predicate result.</param>
    /// <returns>Boxed Boolean or null.</returns>
    internal static object? Box(bool? value) => value switch
    {
        true => BooleanValues[1],
        false => BooleanValues[0],
        null => null,
    };

    /// <summary>Compares values using binary UTF-8 text and decimal numeric semantics.</summary>
    /// <param name="left">The left value.</param>
    /// <param name="right">The right value.</param>
    /// <returns>The comparison result.</returns>
    /// <exception cref="InvalidOperationException">Incompatible values.</exception>
    internal static int Compare(object? left, object? right)
    {
        if (left is null)
        {
            return right is null ? 0 : 1;
        }

        if (right is null)
        {
            return -1;
        }

        if (left is string text && right is string other)
        {
            return CompareText(text, other);
        }

        if (IsNumber(left) && IsNumber(right))
        {
            return Convert.ToDecimal(left, CultureInfo.InvariantCulture).CompareTo(Convert.ToDecimal(right, CultureInfo.InvariantCulture));
        }

        if (left is IComparable comparable && left.GetType() == right.GetType())
        {
            return comparable.CompareTo(right);
        }

        throw new InvalidOperationException("SQL values must have compatible comparable types.");
    }

    /// <summary>Identifies supported numeric values.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The query operation result.</returns>
    internal static bool IsNumber(object? value) => value is byte or sbyte or short or ushort or int or uint || IsWideNumber(value);

    /// <summary>Compares text in binary UTF-8 order without allocating encoded buffers.</summary>
    /// <param name="text">Left value.</param>
    /// <param name="other">Right value.</param>
    /// <returns>Relative order.</returns>
    private static int CompareText(string text, string other)
    {
        var common = text.AsSpan().CommonPrefixLength(other.AsSpan());
        return common == Math.Min(text.Length, other.Length)
            ? text.Length.CompareTo(other.Length)
            : ScalarOrder(text[common]).CompareTo(ScalarOrder(other[common]));
    }

    /// <summary>Ranks supplementary characters after the BMP at the first differing UTF-16 code unit.</summary>
    /// <param name="value">Differing code unit. When two high surrogates match, low surrogates compare directly.</param>
    /// <returns>Rank matching UTF-8 binary order for valid Unicode.</returns>
    private static int ScalarOrder(char value) => char.IsHighSurrogate(value) ? value + char.MaxValue : value;

    /// <summary>Identifies wide integral and floating-point values.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The query operation result.</returns>
    private static bool IsWideNumber(object? value) => value is long or ulong or float or double or decimal;
}
