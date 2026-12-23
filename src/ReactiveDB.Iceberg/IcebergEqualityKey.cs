// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>A value-comparable tuple of supported Iceberg equality-delete cells.</summary>
/// <remarks>The caller owns the array and must preserve its contents while the key is stored in an index. A temporary lookup key may reuse a probe array.</remarks>
internal readonly struct IcebergEqualityKey : IEquatable<IcebergEqualityKey>
{
    /// <summary>Supported scalar and binary cell types.</summary>
    private static readonly HashSet<Type> SupportedTypes =
    [
        typeof(string), typeof(byte[]), typeof(int), typeof(long), typeof(bool), typeof(decimal),
        typeof(DateTime), typeof(DateTimeOffset), typeof(DateOnly), typeof(TimeOnly), typeof(TimeSpan), typeof(Guid),
    ];

    /// <summary>The caller-owned cells, or null for the default empty key.</summary>
    private readonly object?[]? _values;

    /// <summary>Initializes a new instance of the <see cref="IcebergEqualityKey"/> struct.</summary>
    /// <param name="values">Caller-owned supported cells.</param>
    /// <exception cref="ArgumentNullException">The array is null.</exception>
    /// <exception cref="NotSupportedException">A cell has an unsupported type.</exception>
    internal IcebergEqualityKey(object?[] values)
    {
        ArgumentNullException.ThrowIfNull(values);
        foreach (var value in values)
        {
            if (value is not null && !SupportedTypes.Contains(value.GetType()))
            {
                throw new NotSupportedException($"Iceberg equality deletes do not support cells of type '{value.GetType()}'.");
            }
        }

        _values = values;
    }

    /// <summary>Compares supported cells by value and integers after promotion to long.</summary>
    /// <param name="other">The key to compare.</param>
    /// <returns>Whether all cells are equal in the same order.</returns>
    public bool Equals(IcebergEqualityKey other)
    {
        var length = _values?.Length ?? 0;
        if (length != (other._values?.Length ?? 0))
        {
            return false;
        }

        for (var index = 0; index < length; index++)
        {
            var equal = CellEquals(_values![index], other._values![index]);
            if (!equal)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Compares this key with a boxed key.</summary>
    /// <param name="obj">The value to compare.</param>
    /// <returns>Whether the value is an equal key.</returns>
    public override bool Equals(object? obj) => obj is IcebergEqualityKey other && Equals(other);

    /// <summary>Hashes the ordered cells with the same integer and binary semantics as equality.</summary>
    /// <returns>The tuple hash code.</returns>
    public override int GetHashCode()
    {
        var hash = default(HashCode);
        if (_values is not null)
        {
            foreach (var value in _values)
            {
                if (value is int number)
                {
                    hash.Add((long)number);
                }
                else if (value is byte[] bytes)
                {
                    hash.AddBytes(bytes);
                }
                else
                {
                    hash.Add(value);
                }
            }
        }

        return hash.ToHashCode();
    }

    /// <summary>Compares cells with integer promotion and structural binary semantics.</summary>
    /// <param name="left">The left cell.</param>
    /// <param name="right">The right cell.</param>
    /// <returns>Whether the cells are equal.</returns>
    private static bool CellEquals(object? left, object? right) => left switch
    {
        int number => IntegerEquals(number, right),
        long number => IntegerEquals(number, right),
        byte[] bytes => right is byte[] otherBytes && bytes.AsSpan().SequenceEqual(otherBytes),
        _ => Equals(left, right),
    };

    /// <summary>Compares an integer without allocating a promoted box.</summary>
    /// <param name="left">The promoted integer.</param>
    /// <param name="right">The other cell.</param>
    /// <returns>Whether the other cell is an equal integer.</returns>
    private static bool IntegerEquals(long left, object? right) => right switch
    {
        int number => left == number,
        long number => left == number,
        _ => false,
    };
}
