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
}
