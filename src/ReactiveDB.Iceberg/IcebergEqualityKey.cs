// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>A value-comparable tuple of supported Iceberg equality-delete cells.</summary>
/// <remarks>The caller owns the array and must preserve its contents while the key is stored in an index. A temporary lookup key may reuse a probe array.</remarks>
internal readonly struct IcebergEqualityKey : IEquatable<IcebergEqualityKey>
{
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
            if (value is not (null or int or long or bool or string or byte[]) && !IsSupported(value))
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
                    AddScalar(ref hash, value);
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
        _ => ScalarEquals(left, right),
    };

    /// <summary>Validates the less common cells before any key is inserted.</summary>
    /// <param name="value">Non-null cell.</param>
    /// <returns>Whether this type has a defined equality representation.</returns>
    private static bool IsSupported(object value) =>
        value is DateOnly or TimeOnly or TimeSpan or Guid || DecimalCell(value).HasValue || TimestampCell(value).HasValue;

    /// <summary>Compares exact values across physical encodings.</summary>
    /// <param name="left">First cell.</param>
    /// <param name="right">Second cell.</param>
    /// <returns>Whether the logical values agree.</returns>
    private static bool ScalarEquals(object? left, object? right)
    {
        if (DecimalCell(left) is { } number)
        {
            return DecimalCell(right) == number;
        }

        return TimestampCell(left) is { } timestamp ? TimestampCell(right) == timestamp : Equals(left, right);
    }

    /// <summary>Hashes the same canonical values used for equality without boxing them.</summary>
    /// <param name="hash">Tuple hash builder.</param>
    /// <param name="value">Physical cell.</param>
    private static void AddScalar(ref HashCode hash, object? value)
    {
        if (DecimalCell(value) is { } number)
        {
            hash.Add(number);
        }
        else if (TimestampCell(value) is { } timestamp)
        {
            hash.Add(timestamp);
        }
        else
        {
            hash.Add(value);
        }
    }

    /// <summary>Normalizes decimal encodings without floating-point conversion.</summary>
    /// <param name="value">Physical value.</param>
    /// <returns>The exact decimal or null for another type.</returns>
    private static IcebergDecimal? DecimalCell(object? value) => value switch
    {
        decimal number => IcebergDecimal.From(number),
        ExactDecimal number => IcebergDecimal.From(number),
        AvroDecimal number => IcebergDecimal.From(number),
        OrcDecimal number => IcebergDecimal.From(number),
        _ => null,
    };

    /// <summary>Preserves precision and distinguishes local clocks from instants.</summary>
    /// <param name="value">Physical value.</param>
    /// <returns>Timestamp or null for another type.</returns>
    private static NanosecondTimestamp? TimestampCell(object? value) => value switch
    {
        DateTime time => IcebergTimestamp.From(time),
        DateTimeOffset time => IcebergTimestamp.From(time),
        OrcTimestamp time => IcebergTimestamp.From(time),
        NanosecondTimestamp time => time,
        _ => null,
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
