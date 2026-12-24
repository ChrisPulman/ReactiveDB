// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB;

/// <summary>Exact Arrow decimal encoding and decoding.</summary>
public static partial class ArrowIpc
{
    /// <summary>Reads signed little-endian decimal coefficients, preserving null slots.</summary>
    /// <param name="validity">The validated validity bitmap.</param>
    /// <param name="data">The coefficient buffer.</param>
    /// <param name="rows">The row count.</param>
    /// <param name="field">The decimal field.</param>
    /// <returns>The exact decimal values.</returns>
    /// <exception cref="FormatException">The buffer or a coefficient is malformed.</exception>
    private static object?[] ReadDecimals(ReadOnlyMemory<byte> validity, ReadOnlyMemory<byte> data, int rows, in ArrowIpcField field)
    {
        var type = field.DecimalType!;
        var width = field.ByteWidth;
        if (data.Length < (long)rows * width)
        {
            throw new FormatException($"Arrow decimal buffer for field '{field.Name}' is malformed.");
        }

        var values = new object?[rows];
        for (var row = 0; row < rows; row++)
        {
            if (IsNull(validity.Span, row))
            {
                continue;
            }

            var coefficient = new BigInteger(data.Span.Slice(row * width, width));
            if (!type.Fits(coefficient))
            {
                throw new FormatException($"Arrow decimal coefficient for field '{field.Name}' exceeds its precision.");
            }

            values[row] = new ArrowDecimalValue(coefficient, type.Scale);
        }

        return values;
    }

    /// <summary>Writes exact signed coefficients and sign extends each physical slot.</summary>
    /// <param name="values">Column values.</param>
    /// <param name="body">Message body.</param>
    /// <param name="buffers">Buffer offset and length words.</param>
    /// <param name="type">The decimal schema.</param>
    /// <exception cref="ArgumentException">A value has an incompatible type, scale, or coefficient.</exception>
    private static void WriteDecimals(ReadOnlySpan<object?> values, MemoryStream body, List<long> buffers, ArrowDecimalType type)
    {
        const byte negativeExtension = byte.MaxValue;
        var width = type.BitWidth / BitsPerByte;
        var data = ReserveBuffer(body, buffers, checked(values.Length * width));
        for (var row = 0; row < values.Length; row++)
        {
            var slot = data.Slice(row * width, width);
            if (values[row] is null)
            {
                slot.Clear();
                continue;
            }

            var value = (ArrowDecimalValue)values[row]!;
            if (value.Scale != type.Scale || !type.Fits(value.Coefficient))
            {
                throw new ArgumentException("Decimal value must match its declared scale and precision.", nameof(values));
            }

            slot.Fill(value.Coefficient.Sign < 0 ? negativeExtension : byte.MinValue);
            _ = value.Coefficient.TryWriteBytes(slot, out _);
        }
    }
}
