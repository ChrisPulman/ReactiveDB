// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;

namespace ReactiveDB;

/// <summary>Collects occupied integral positions.</summary>
internal sealed class SqlBitStringAggregate
{
    /// <summary>Aggregate identifier.</summary>
    internal const string Name = "BITSTRING_AGG";

    /// <summary>Distinct occupied positions.</summary>
    private readonly HashSet<Int128> _positions = [];

    /// <summary>Optional fixed minimum.</summary>
    private readonly BigInteger? _lower;

    /// <summary>Optional fixed maximum.</summary>
    private readonly BigInteger? _upper;

    /// <summary>Occupied positions after promotion beyond the fixed width.</summary>
    private HashSet<BigInteger>? _widePositions;

    /// <summary>Initializes a new instance of the <see cref="SqlBitStringAggregate"/> class.</summary>
    /// <param name="bounds">Serialized bounds.</param>
    internal SqlBitStringAggregate(string? bounds)
    {
        if (bounds is null)
        {
            return;
        }

        var parts = bounds.Split(':');
        _lower = BigInteger.Parse(parts[0], CultureInfo.InvariantCulture);
        _upper = BigInteger.Parse(parts[1], CultureInfo.InvariantCulture);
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

        var low = Integer(lower);
        var high = Integer(upper);
        Validate(low, high);
        return $"{low.ToString(CultureInfo.InvariantCulture)}:{high.ToString(CultureInfo.InvariantCulture)}";
    }

    /// <summary>Records an integral observation.</summary>
    /// <param name="value">Observation.</param>
    /// <exception cref="FormatException">Invalid position.</exception>
    internal void Add(object value)
    {
        if (_widePositions is null && !_lower.HasValue && !SqlBigNumber.IsExtended(value))
        {
            _ = _positions.Add(SqlBits.Integer(value));
            return;
        }

        var position = Integer(value);
        if (_lower.HasValue && (position < _lower.Value || position > _upper!.Value))
        {
            throw new FormatException("BITSTRING_AGG value is outside its bounds.");
        }

        if (_widePositions is null)
        {
            _widePositions = [];
            foreach (var existing in _positions)
            {
                _ = _widePositions.Add(existing);
            }

            _positions.Clear();
        }

        _ = _widePositions.Add(position);
    }

    /// <summary>Materializes occupied positions using the accumulator's native width.</summary>
    /// <returns>Packed occupied bits.</returns>
    internal BitString Result() => _widePositions is null ? Pack(_positions) : Pack(_widePositions);

    /// <summary>Reads an integral position without narrowing.</summary>
    /// <param name="value">Position or bound.</param>
    /// <returns>The exact integer.</returns>
    /// <exception cref="FormatException">Unsupported input type.</exception>
    private static BigInteger Integer(object value) => SqlBigNumber.IsInteger(value)
        ? SqlBigNumber.Integer(value)
        : throw new FormatException("Bit operations require integer values.");

    /// <summary>Rejects reversed and unrepresentable ranges.</summary>
    /// <param name="low">Minimum.</param>
    /// <param name="high">Maximum.</param>
    /// <exception cref="FormatException">Invalid range.</exception>
    private static void Validate(BigInteger low, BigInteger high)
    {
        if (high < low || high - low >= int.MaxValue)
        {
            throw new FormatException("BITSTRING_AGG range is invalid or too large.");
        }
    }

    /// <summary>Computes relative indices only after validating the exact output span.</summary>
    /// <typeparam name="T">Position carrier.</typeparam>
    /// <param name="positions">Nonempty set of positions.</param>
    /// <returns>Occupied bit string.</returns>
    private BitString Pack<T>(HashSet<T> positions)
        where T : IBinaryInteger<T>
    {
        using var items = positions.GetEnumerator();
        _ = items.MoveNext();
        var low = items.Current;
        var high = low;
        while (items.MoveNext())
        {
            low = T.Min(low, items.Current);
            high = T.Max(high, items.Current);
        }

        var first = _lower ?? BigInteger.CreateChecked(low);
        var last = _upper ?? BigInteger.CreateChecked(high);
        Validate(first, last);
        const int bitsPerByte = 8;
        const int highBit = 0x80;
        var length = (int)(last - first + 1);
        var result = new byte[((length - 1) / bitsPerByte) + 1];
        var origin = T.CreateChecked(first);
        foreach (var value in positions)
        {
            var index = int.CreateChecked(value - origin);
            result[index / bitsPerByte] |= (byte)(highBit >> (index % bitsPerByte));
        }

        return new(result, length);
    }
}
