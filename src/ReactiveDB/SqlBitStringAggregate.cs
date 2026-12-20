// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB;

/// <summary>Collects occupied integral positions.</summary>
internal sealed class SqlBitStringAggregate
{
    /// <summary>Aggregate identifier.</summary>
    internal const string Name = "BITSTRING_AGG";

    /// <summary>Distinct occupied positions.</summary>
    private readonly HashSet<Int128> _positions = [];

    /// <summary>Optional fixed minimum.</summary>
    private readonly Int128? _lower;

    /// <summary>Optional fixed maximum.</summary>
    private readonly Int128? _upper;

    /// <summary>Initializes a new instance of the <see cref="SqlBitStringAggregate"/> class.</summary>
    /// <param name="bounds">Serialized bounds.</param>
    internal SqlBitStringAggregate(string? bounds)
    {
        if (bounds is null)
        {
            return;
        }

        var parts = bounds.Split(':');
        _lower = Int128.Parse(parts[0], CultureInfo.InvariantCulture);
        _upper = Int128.Parse(parts[1], CultureInfo.InvariantCulture);
    }

    /// <summary>Validates and binds optional constant bounds.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="parts">Arguments.</param>
    /// <returns>Serialized bounds.</returns>
    /// <exception cref="FormatException">Invalid argument count.</exception>
    internal static string? Bind<T>(string[] parts)
    {
        const int boundCount = 3;
        if (parts.Length is not (1 or boundCount))
        {
            throw new FormatException("BITSTRING_AGG requires one or three arguments.");
        }

        if (parts.Length == 1)
        {
            return null;
        }

        var empty = new Dictionary<string, Func<T, object?>>(StringComparer.OrdinalIgnoreCase);
        return Bounds(new SqlExpression<T>(parts[1], empty).Bind()(default!), new SqlExpression<T>(parts[2], empty).Bind()(default!));
    }

    /// <summary>Validates constant bounds.</summary>
    /// <param name="lower">Minimum.</param>
    /// <param name="upper">Maximum.</param>
    /// <returns>Serialized bounds.</returns>
    /// <exception cref="FormatException">Invalid bounds.</exception>
    internal static string Bounds(object? lower, object? upper)
    {
        if (lower is null || upper is null)
        {
            throw new FormatException("BITSTRING_AGG bounds cannot be null.");
        }

        var low = SqlBits.Integer(lower);
        var high = SqlBits.Integer(upper);
        Validate(low, high);
        return $"{low.ToString(CultureInfo.InvariantCulture)}:{high.ToString(CultureInfo.InvariantCulture)}";
    }

    /// <summary>Records an integral observation.</summary>
    /// <param name="value">Observation.</param>
    /// <exception cref="FormatException">Invalid position.</exception>
    internal void Add(object value)
    {
        var position = SqlBits.Integer(value);
        if (_lower.HasValue && (position < _lower.Value || position > _upper!.Value))
        {
            throw new FormatException("BITSTRING_AGG value is outside its bounds.");
        }

        _ = _positions.Add(position);
    }

    /// <summary>Materializes the occupied positions.</summary>
    /// <returns>Packed occupied bits.</returns>
    internal BitString Result()
    {
        var low = _lower ?? Int128.MaxValue;
        var high = _upper ?? Int128.MinValue;
        foreach (var position in _positions)
        {
            low = Int128.Min(low, position);
            high = Int128.Max(high, position);
        }

        Validate(low, high);
        const int bitsPerByte = 8;
        const int highBit = 0x80;
        var length = (int)(high - low + 1);
        var result = new byte[((length - 1) / bitsPerByte) + 1];
        foreach (var value in _positions)
        {
            var index = (int)(value - low);
            result[index / bitsPerByte] |= (byte)(highBit >> (index % bitsPerByte));
        }

        return new(result, length);
    }

    /// <summary>Rejects reversed and unrepresentable ranges.</summary>
    /// <param name="low">Minimum.</param>
    /// <param name="high">Maximum.</param>
    /// <exception cref="FormatException">Invalid range.</exception>
    private static void Validate(Int128 low, Int128 high)
    {
        if (high < low || (System.Numerics.BigInteger)high - (System.Numerics.BigInteger)low >= int.MaxValue)
        {
            throw new FormatException("BITSTRING_AGG range is invalid or too large.");
        }
    }
}
