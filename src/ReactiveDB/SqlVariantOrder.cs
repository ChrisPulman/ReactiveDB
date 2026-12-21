// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB;

/// <summary>Structural ordering and compatible hashing for frozen variant payloads.</summary>
internal static class SqlVariantOrder
{
    /// <summary>Shared exact numeric domain.</summary>
    private const string Number = "NUMBER";

    /// <summary>Shared floating point domain.</summary>
    private const string Floating = "FLOAT";

    /// <summary>Decimal radix.</summary>
    private const int Radix = 10;

    /// <summary>Compares frozen values, with exact numeric types sharing one domain.</summary>
    /// <param name="left">First value.</param>
    /// <param name="right">Second value.</param>
    /// <returns>The ordering.</returns>
    internal static int Compare(object? left, object? right)
    {
        if (ReferenceEquals(left, right))
        {
            return 0;
        }

        var category = Domain(left);
        var result = string.CompareOrdinal(category, Domain(right));
        return result != 0 ? result : category switch
        {
            Floating => Widen(left!).CompareTo(Widen(right!)),
            Number => CompareNumbers(left!, right!),
            "OBJECT" => CompareObjects((IReadOnlyDictionary<string, object?>)left!, (IReadOnlyDictionary<string, object?>)right!),
            "ARRAY" => CompareArrays((IReadOnlyList<object?>)left!, (IReadOnlyList<object?>)right!),
            _ when SqlExtendedTemporal.IsCalendar(left) => SqlExtendedTemporal.Compare(left!, right!),
            _ => CompareLeaves(left!, right!)
        };
    }

    /// <summary>Hashes a value using the same equality domains as comparison.</summary>
    /// <param name="value">Frozen value.</param>
    /// <returns>The hash.</returns>
    internal static int Hash(object? value)
    {
        HashCode hash = default;
        var category = Domain(value);
        hash.Add(category, StringComparer.Ordinal);
        if (category == Number)
        {
            var (coefficient, scale) = Parts(value!);
            while (scale > 0 && coefficient % Radix == 0)
            {
                coefficient /= Radix;
                scale--;
            }

            hash.Add(coefficient);
            hash.Add(scale);
        }
        else if (value is float single)
        {
            hash.Add((double)single);
        }
        else if (SqlExtendedTemporal.IsCalendar(value))
        {
            hash.Add(SqlExtendedTemporal.Hash(value!));
        }
        else if (value is IReadOnlyDictionary<string, object?> map)
        {
            foreach (var pair in map)
            {
                hash.Add(pair.Key, StringComparer.Ordinal);
                hash.Add(Hash(pair.Value));
            }
        }
        else if (value is IReadOnlyList<object?> list)
        {
            foreach (var item in list)
            {
                hash.Add(Hash(item));
            }
        }
        else
        {
            hash.Add(value);
        }

        return hash.ToHashCode();
    }

    /// <summary>Gets the comparison domain.</summary>
    /// <param name="value">Frozen value.</param>
    /// <returns>The domain name.</returns>
    internal static string Domain(object? value)
    {
        if (value is float or double)
        {
            return Floating;
        }

        return SqlComparison.IsNumber(value!) ? Number : SqlVariantTypes.Category(value);
    }

    /// <summary>Widens a floating point payload without rounding.</summary>
    /// <param name="value">Stored floating point value.</param>
    /// <returns>The corresponding double.</returns>
    internal static double Widen(object value) => value is float single ? single : (double)value;

    /// <summary>Compares scalar payloads.</summary>
    /// <param name="left">First scalar.</param>
    /// <param name="right">Second scalar.</param>
    /// <returns>The ordering.</returns>
    private static int CompareLeaves(object left, object right) => SqlVariantTypes.Category(left) switch
    {
        "VARCHAR" => string.CompareOrdinal((string)left, (string)right),
        "BLOB" => ((Blob)left).Bytes.SequenceCompareTo(((Blob)right).Bytes),
        "BIT" => ((BitString)left).CompareTo((BitString)right),
        _ => ((IComparable)left).CompareTo(right)
    };

    /// <summary>Compares exact numbers.</summary>
    /// <param name="left">First number.</param>
    /// <param name="right">Second number.</param>
    /// <returns>The ordering.</returns>
    private static int CompareNumbers(object left, object right)
    {
        var (lc, ls) = Parts(left);
        var (rc, rs) = Parts(right);
        return ls == rs ? lc.CompareTo(rc) : (lc * BigInteger.Pow(Radix, rs)).CompareTo(rc * BigInteger.Pow(Radix, ls));
    }

    /// <summary>Compares objects in frozen key order.</summary>
    /// <param name="left">First object.</param>
    /// <param name="right">Second object.</param>
    /// <returns>The ordering.</returns>
    private static int CompareObjects(IReadOnlyDictionary<string, object?> left, IReadOnlyDictionary<string, object?> right)
    {
        using var le = left.GetEnumerator();
        using var re = right.GetEnumerator();
        while (true)
        {
            var lm = le.MoveNext();
            var rm = re.MoveNext();
            if (!lm || !rm)
            {
                return lm.CompareTo(rm);
            }

            var result = string.CompareOrdinal(le.Current.Key, re.Current.Key);
            if (result == 0)
            {
                result = Compare(le.Current.Value, re.Current.Value);
            }

            if (result != 0)
            {
                return result;
            }
        }
    }

    /// <summary>Compares array elements lexicographically.</summary>
    /// <param name="left">First array.</param>
    /// <param name="right">Second array.</param>
    /// <returns>The ordering.</returns>
    private static int CompareArrays(IReadOnlyList<object?> left, IReadOnlyList<object?> right)
    {
        for (var i = 0; i < Math.Min(left.Count, right.Count); i++)
        {
            var result = Compare(left[i], right[i]);
            if (result != 0)
            {
                return result;
            }
        }

        return left.Count.CompareTo(right.Count);
    }

    /// <summary>Extracts an exact decimal coefficient and scale.</summary>
    /// <param name="value">Exact number.</param>
    /// <returns>Coefficient and scale.</returns>
    private static (BigInteger Coefficient, int Scale) Parts(object value) => value switch
    {
        decimal or ExactDecimal => SqlExactDecimal.Parts(value),
        _ => (Integer(value), 0)
    };

    /// <summary>Widens integer payloads exactly.</summary>
    /// <param name="value">Integer payload.</param>
    /// <returns>The integer.</returns>
    private static BigInteger Integer(object value) => SqlVariantTypes.Category(value) switch
    {
        "INT8" => (sbyte)value,
        "INT16" => (short)value,
        "INT32" => (int)value,
        "INT64" => (long)value,
        "INT128" => (BigInteger)(Int128)value,
        _ => Unsigned(value)
    };

    /// <summary>Widens unsigned or arbitrary precision integers.</summary>
    /// <param name="value">Integer payload.</param>
    /// <returns>The integer.</returns>
    private static BigInteger Unsigned(object value) => SqlVariantTypes.Category(value) switch
    {
        "UINT8" => (byte)value,
        "UINT16" => (ushort)value,
        "UINT32" => (uint)value,
        "UINT64" => (ulong)value,
        "UINT128" => (BigInteger)(UInt128)value,
        _ => (BigInteger)value
    };
}
