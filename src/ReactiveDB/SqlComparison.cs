// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;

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
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static int Compare(object? left, object? right) => CompareValue(left, right, 0);

    /// <summary>Identifies supported numeric values.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The query operation result.</returns>
    internal static bool IsNumber(object? value) => value is byte or sbyte or short or ushort or int or uint || IsWideNumber(value);

    /// <summary>Promotes dates to midnight for comparison and key normalization.</summary>
    /// <param name="value">Scalar value.</param>
    /// <returns>The normalized scalar.</returns>
    internal static object? PromoteDate(object? value) => value is DateOnly date ? date.ToDateTime(TimeOnly.MinValue) : value;

    /// <summary>Recognizes both stored BLOB values and mapped byte arrays.</summary>
    /// <param name="value">Candidate value.</param>
    /// <param name="bytes">Binary payload when recognized.</param>
    /// <returns>Whether the value is binary.</returns>
    internal static bool TryBinary(object? value, out ReadOnlySpan<byte> bytes)
    {
        switch (value)
        {
            case Blob blob:
            {
                bytes = blob.Bytes;
                return true;
            }

            case byte[] array:
            {
                bytes = array;
                return true;
            }

            default:
            {
                bytes = default;
                return false;
            }
        }
    }

    /// <summary>Compares text in binary UTF-8 order without allocating encoded buffers.</summary>
    /// <param name="text">Left value.</param>
    /// <param name="other">Right value.</param>
    /// <returns>Relative order.</returns>
    internal static int CompareText(string text, string other)
    {
        var common = text.AsSpan().CommonPrefixLength(other.AsSpan());
        return common == Math.Min(text.Length, other.Length)
            ? text.Length.CompareTo(other.Length)
            : ScalarOrder(text[common]).CompareTo(ScalarOrder(other[common]));
    }

    /// <summary>Compares scalar and nested values using SQL null ordering.</summary>
    /// <param name="left">First value.</param>
    /// <param name="right">Second value.</param>
    /// <param name="depth">Active list depth.</param>
    /// <returns>Relative order.</returns>
    private static int CompareValue(object? left, object? right, int depth)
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

        if (left is BitString bits && right is BitString otherBits)
        {
            return bits.CompareTo(otherBits);
        }

        return IsNumber(left) && IsNumber(right) ? SqlNumericKeys.Compare(left, right) : CompareOther(left, right, depth);
    }

    /// <summary>Compares two values in declaration order.</summary>
    /// <param name="left">Enum operand.</param>
    /// <param name="right">Enum or text operand.</param>
    /// <returns>Relative label order.</returns>
    /// <exception cref="FormatException">Incompatible domain or label.</exception>
    private static int CompareEnum(SqlEnumValue left, object right) =>
        left.Domain.Convert(right) is SqlEnumValue item
            ? Nullable.Compare(left.Code, item.Code)
            : throw new FormatException("Expected a label from the same enum domain.");

    /// <summary>Handles binary and structured values after scalar dispatch.</summary>
    /// <param name="left">First operand.</param>
    /// <param name="right">Second operand.</param>
    /// <param name="depth">Active list depth.</param>
    /// <returns>Relative order.</returns>
    private static int CompareOther(object left, object right, int depth)
    {
        if (left is SqlEnumValue firstEnum)
        {
            return CompareEnum(firstEnum, right);
        }

        if (right is SqlEnumValue secondEnum)
        {
            return -CompareEnum(secondEnum, left);
        }

        return TryBinary(left, out var binary) && TryBinary(right, out var payload) ? binary.SequenceCompareTo(payload) : CompareStructured(left, right, depth);
    }

    /// <summary>Compares list elements lexicographically, with shorter prefixes first.</summary>
    /// <param name="left">Left operand.</param>
    /// <param name="right">Right operand.</param>
    /// <param name="depth">Active list depth.</param>
    /// <returns>Relative order.</returns>
    /// <exception cref="InvalidOperationException">Incompatible values.</exception>
    private static int CompareStructured(object left, object right, int depth)
    {
        if (SqlExtendedTemporal.IsCalendar(left) && SqlExtendedTemporal.IsCalendar(right))
        {
            return SqlExtendedTemporal.Compare(left, right);
        }

        if (left is SqlTuple tuple && right is SqlTuple otherTuple)
        {
            return CompareTuples(tuple, otherTuple, depth);
        }

        if (left is SqlUnion.Value union && right is SqlUnion.Value otherUnion)
        {
            SqlKeyComparer.CheckDepth(depth);
            var tag = StringComparer.OrdinalIgnoreCase.Compare(union.Label, otherUnion.Label);
            return tag != 0 ? tag : CompareValue(union.Member, otherUnion.Member, depth + 1);
        }

        return CompareSequenceOrScalar(left, right, depth);
    }

    /// <summary>Compares remaining lists or ordinary scalar values.</summary>
    /// <param name="left">First operand.</param>
    /// <param name="right">Second operand.</param>
    /// <param name="depth">Current nesting depth.</param>
    /// <returns>Relative order.</returns>
    private static int CompareSequenceOrScalar(object left, object right, int depth)
    {
        if (left is IList first && left is not byte[] && right is IList second && right is not byte[])
        {
            SqlKeyComparer.CheckDepth(depth);
            var common = Math.Min(first.Count, second.Count);
            for (var i = 0; i < common; i++)
            {
                var result = CompareValue(first[i], second[i], depth + 1);
                if (result != 0)
                {
                    return result;
                }
            }

            return first.Count.CompareTo(second.Count);
        }

        return (left, right) switch
        {
            (SqlEndOfDay, TimeOnly) => 1,
            (TimeOnly, SqlEndOfDay) => -1,
            (SqlEndOfDay, SqlEndOfDay) => 0,
            _ => CompareObjects(PromoteDate(left)!, PromoteDate(right)!),
        };
    }

    /// <summary>Compares tuple fields lexicographically, with shorter prefixes first.</summary>
    /// <param name="left">First tuple.</param>
    /// <param name="right">Second tuple.</param>
    /// <param name="depth">Active composite depth.</param>
    /// <returns>Relative order.</returns>
    private static int CompareTuples(SqlTuple left, SqlTuple right, int depth)
    {
        SqlKeyComparer.CheckDepth(depth);
        var common = Math.Min(left.Count, right.Count);
        for (var i = 0; i < common; i++)
        {
            var result = CompareValue(left[i], right[i], depth + 1);
            if (result != 0)
            {
                return result;
            }
        }

        return left.Count.CompareTo(right.Count);
    }

    /// <summary>Orders two geometry values or two application-defined values.</summary>
    /// <param name="left">First value.</param>
    /// <param name="right">Second value.</param>
    /// <returns>Relative order, or null for other operands.</returns>
    private static int? CompareExtensions(object left, object right) => (left, right) switch
    {
        (ManagedGeometry first, ManagedGeometry second) => first.CompareTo(second),
        (ExtensionValue first, ExtensionValue second) => first.CompareTo(second),
        _ => null,
    };

    /// <summary>Compares maps or compatible CLR values after list handling.</summary>
    /// <param name="left">First value.</param>
    /// <param name="right">Second value.</param>
    /// <returns>Relative order.</returns>
    /// <exception cref="InvalidOperationException">Incompatible operands.</exception>
    private static int CompareObjects(object left, object right)
    {
        if (CompareExtensions(left, right) is { } order)
        {
            return order;
        }

        if (left is Variant first && right is Variant second)
        {
            return SqlVariantOrder.Compare(first.Value, second.Value);
        }

        if (left is SqlMap map && right is SqlMap entries)
        {
            return map.Compare(entries);
        }

        if (left is IComparable comparable && left.GetType() == right.GetType())
        {
            return comparable.CompareTo(right);
        }

        throw new InvalidOperationException("SQL values must have compatible comparable types.");
    }

    /// <summary>Ranks supplementary characters after the BMP at the first differing UTF-16 code unit.</summary>
    /// <param name="value">Differing code unit. When two high surrogates match, low surrogates compare directly.</param>
    /// <returns>Rank matching UTF-8 binary order for valid Unicode.</returns>
    private static int ScalarOrder(char value) => char.IsHighSurrogate(value) ? value + char.MaxValue : value;

    /// <summary>Identifies wide integral and floating-point values.</summary>
    /// <param name="value">The value.</param>
    /// <returns>The query operation result.</returns>
    private static bool IsWideNumber(object? value) => value is UInt128 or System.Numerics.BigInteger or Int128 or long or ulong or float or double or decimal or ExactDecimal;
}
