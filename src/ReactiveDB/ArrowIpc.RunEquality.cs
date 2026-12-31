// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Compares snapshotted values when forming Arrow runs.</summary>
public static partial class ArrowIpc
{
    /// <summary>Tests exact equality of two snapshotted values belonging to the same field.</summary>
    /// <param name="left">The first value.</param>
    /// <param name="right">The second value.</param>
    /// <returns>Whether both values have the same stored representation.</returns>
    internal static bool SameRun(object? left, object? right)
    {
        if (ReferenceEquals(left, right))
        {
            return true;
        }

        return left switch
        {
            float value => right is float other && BitConverter.SingleToInt32Bits(value) == BitConverter.SingleToInt32Bits(other),
            double value => right is double other && BitConverter.DoubleToInt64Bits(value) == BitConverter.DoubleToInt64Bits(other),
            Half value => right is Half other && BitConverter.HalfToInt16Bits(value) == BitConverter.HalfToInt16Bits(other),
            DateTimeOffset value => right is DateTimeOffset other && value.EqualsExact(other),
            _ => SameRunPayload(left, right),
        };
    }

    /// <summary>Compares mutable payload snapshots or ordinary scalar values.</summary>
    /// <param name="left">The first value.</param>
    /// <param name="right">The second value.</param>
    /// <returns>Whether the payloads are equal.</returns>
    private static bool SameRunPayload(object? left, object? right) => left switch
    {
        byte[] value => right is byte[] other && value.AsSpan().SequenceEqual(other),
        ArrowUnionValue value => right is ArrowUnionValue other && value.TypeId == other.TypeId && SameRun(value.Value, other.Value),
        object?[] value => right is object?[] other && SameRunItems(value, other),
        Dictionary<string, object?> value => right is Dictionary<string, object?> other && SameRunFields(value, other),
        KeyValuePair<object, object?>[] value => right is KeyValuePair<object, object?>[] other && SameRunEntries(value, other),
        _ => Equals(left, right),
    };

    /// <summary>Compares ordered list items recursively.</summary>
    /// <param name="left">The first list.</param>
    /// <param name="right">The second list.</param>
    /// <returns>Whether the lists are equal.</returns>
    private static bool SameRunItems(object?[] left, object?[] right)
    {
        if (left.Length != right.Length)
        {
            return false;
        }

        for (var index = 0; index < left.Length; index++)
        {
            if (!SameRun(left[index], right[index]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Compares ordered map entries recursively.</summary>
    /// <param name="left">The first map.</param>
    /// <param name="right">The second map.</param>
    /// <returns>Whether the maps are equal.</returns>
    private static bool SameRunEntries(KeyValuePair<object, object?>[] left, KeyValuePair<object, object?>[] right)
    {
        if (left.Length != right.Length)
        {
            return false;
        }

        for (var index = 0; index < left.Length; index++)
        {
            if (!SameRun(left[index].Key, right[index].Key) || !SameRun(left[index].Value, right[index].Value))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Compares struct fields by ordinal name and recursive value equality.</summary>
    /// <param name="left">The first struct.</param>
    /// <param name="right">The second struct.</param>
    /// <returns>Whether the structs are equal.</returns>
    private static bool SameRunFields(Dictionary<string, object?> left, Dictionary<string, object?> right)
    {
        if (left.Count != right.Count)
        {
            return false;
        }

        var ordinalRight = right.Comparer == StringComparer.Ordinal || right.Comparer == EqualityComparer<string>.Default
            ? right
            : new Dictionary<string, object?>(right, StringComparer.Ordinal);
        foreach (var (name, value) in left)
        {
            if (!ordinalRight.TryGetValue(name, out var other) || !SameRun(value, other))
            {
                return false;
            }
        }

        return true;
    }
}
