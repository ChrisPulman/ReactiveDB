// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Compares dictionary values while preserving floating-point representations and binary contents.</summary>
internal sealed class ArrowDictionaryComparer : IEqualityComparer<object>
{
    /// <summary>Initializes a new instance of the <see cref="ArrowDictionaryComparer"/> class.</summary>
    private ArrowDictionaryComparer()
    {
    }

    /// <summary>Gets the shared dictionary value comparer.</summary>
    internal static ArrowDictionaryComparer Instance { get; } = new();

    /// <summary>Compares boxed values using their exact scalar type and floating-point bit patterns.</summary>
    /// <param name="x">The first value.</param>
    /// <param name="y">The second value.</param>
    /// <returns>Whether both values have equal dictionary representations.</returns>
    public new bool Equals(object? x, object? y) => (x, y) switch
    {
        (Half left, Half right) => BitConverter.HalfToUInt16Bits(left) == BitConverter.HalfToUInt16Bits(right),
        (float left, float right) => BitConverter.SingleToInt32Bits(left) == BitConverter.SingleToInt32Bits(right),
        (double left, double right) => BitConverter.DoubleToInt64Bits(left) == BitConverter.DoubleToInt64Bits(right),
        (byte[] left, byte[] right) => left.AsSpan().SequenceEqual(right),
        (ArrowUnionValue left, ArrowUnionValue right) => left.TypeId == right.TypeId && Equals(left.Value, right.Value),
        (object?[] left, object?[] right) => ArrowIpc.SameRun(left, right),
        (Dictionary<string, object?> left, Dictionary<string, object?> right) => ArrowIpc.SameRun(left, right),
        (KeyValuePair<object, object?>[] left, KeyValuePair<object, object?>[] right) => ArrowIpc.SameRun(left, right),
        _ => object.Equals(x, y),
    };

    /// <summary>Computes a hash consistent with exact scalar and binary equality.</summary>
    /// <param name="obj">The value to hash.</param>
    /// <returns>The value's dictionary hash.</returns>
    /// <exception cref="ArgumentNullException">The value is null.</exception>
    public int GetHashCode(object obj)
    {
        ArgumentNullException.ThrowIfNull(obj);

        return obj switch
        {
            Half value => BitConverter.HalfToUInt16Bits(value).GetHashCode(),
            float value => BitConverter.SingleToInt32Bits(value).GetHashCode(),
            double value => BitConverter.DoubleToInt64Bits(value).GetHashCode(),
            byte[] value => GetBinaryHashCode(value),
            ArrowUnionValue value => HashCode.Combine(value.TypeId, value.Value is null ? 0 : GetHashCode(value.Value)),
            object?[] value => GetItemsHashCode(value),
            Dictionary<string, object?> value => GetFieldsHashCode(value),
            KeyValuePair<object, object?>[] value => GetEntriesHashCode(value),
            _ => obj.GetHashCode(),
        };
    }

    /// <summary>Hashes binary contents with the process-wide hash seed.</summary>
    /// <param name="value">The bytes to hash.</param>
    /// <returns>A content-based hash.</returns>
    private static int GetBinaryHashCode(byte[] value)
    {
        HashCode hash = default;
        hash.AddBytes(value.AsSpan());
        return hash.ToHashCode();
    }

    /// <summary>Hashes ordered nested list values.</summary>
    /// <param name="values">Nested values.</param>
    /// <returns>The structural hash.</returns>
    private int GetItemsHashCode(object?[] values)
    {
        HashCode hash = default;
        foreach (var value in values)
        {
            hash.Add(value is null ? 0 : GetHashCode(value));
        }

        return hash.ToHashCode();
    }

    /// <summary>Hashes struct values independent of field enumeration order.</summary>
    /// <param name="values">Nested values.</param>
    /// <returns>The structural hash.</returns>
    private int GetFieldsHashCode(Dictionary<string, object?> values)
    {
        var hash = 0;
        foreach (var (name, value) in values)
        {
            hash ^= HashCode.Combine(StringComparer.Ordinal.GetHashCode(name), value is null ? 0 : GetHashCode(value));
        }

        return hash;
    }

    /// <summary>Hashes ordered map entries.</summary>
    /// <param name="values">Nested values.</param>
    /// <returns>The structural hash.</returns>
    private int GetEntriesHashCode(KeyValuePair<object, object?>[] values)
    {
        HashCode hash = default;
        foreach (var (key, value) in values)
        {
            hash.Add(GetHashCode(key));
            hash.Add(value is null ? 0 : GetHashCode(value));
        }

        return hash.ToHashCode();
    }
}
