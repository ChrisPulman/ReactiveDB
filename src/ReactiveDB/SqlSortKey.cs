// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Numerics;
using System.Text;

namespace ReactiveDB;

/// <summary>Encodes scalar tuples as binary comparable SQL sort keys.</summary>
internal static class SqlSortKey
{
    /// <summary>Fixed numeric width accommodates every finite binary64 value scaled by decimal precision.</summary>
    private const int NumericWidth = 144;

    /// <summary>Value and qualifier pair width.</summary>
    private const int Pair = 2;

    /// <summary>Decimal radix.</summary>
    private const int Radix = 10;

    /// <summary>Decimal fractional precision.</summary>
    private const int DecimalPrecision = 28;

    /// <summary>Common exact scale for SQL decimal normalization.</summary>
    private static readonly BigInteger Scale = BigInteger.Pow(Radix, DecimalPrecision);

    /// <summary>Binds alternating values and explicit order qualifiers.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="args">Value and qualifier readers.</param>
    /// <returns>Binary key reader.</returns>
    /// <exception cref="FormatException">Missing or unpaired arguments.</exception>
    internal static Func<T, object?> Bind<T>(List<Func<T, object?>> args)
    {
        if (args.Count == 0 || args.Count % Pair != 0)
        {
            throw new FormatException("CREATE_SORT_KEY requires value and order pairs.");
        }

        return row =>
        {
            var values = new object?[args.Count];
            for (var index = 0; index < values.Length; index++)
            {
                values[index] = args[index](row);
            }

            return Create(values);
        };
    }

    /// <summary>Encodes independent column directions and null placement.</summary>
    /// <param name="args">Alternating values and qualifiers.</param>
    /// <returns>Owned SQL binary key.</returns>
    /// <exception cref="InvalidOperationException">Invalid qualifier or unsupported value.</exception>
    private static Blob Create(object?[] args)
    {
        List<byte> output = [];
        for (var index = 0; index < args.Length; index += Pair)
        {
            Append(output, args[index], args[index + 1]);
        }

        return new(output.ToArray());
    }

    /// <summary>Appends one column with independent direction and null ordering.</summary>
    /// <param name="output">Destination.</param>
    /// <param name="value">Column value.</param>
    /// <param name="order">Order qualifier.</param>
    /// <exception cref="InvalidOperationException">Invalid qualifier.</exception>
    private static void Append(List<byte> output, object? value, object? order)
    {
        var qualifier = order is string text ? text.Trim().ToUpperInvariant() : string.Empty;
        if (qualifier is not ("ASC NULLS FIRST" or "ASC NULLS LAST" or "DESC NULLS FIRST" or "DESC NULLS LAST"))
        {
            throw new InvalidOperationException("CREATE_SORT_KEY requires ASC or DESC and NULLS FIRST or NULLS LAST.");
        }

        var first = qualifier.EndsWith("FIRST", StringComparison.Ordinal);
        if (value is null)
        {
            output.Add((byte)(first ? 1 : Pair));
            return;
        }

        output.Add((byte)(first ? Pair : 1));
        AppendPayload(output, Payload(value), qualifier.StartsWith("DESC", StringComparison.Ordinal));
    }

    /// <summary>Escapes payload bytes so prefixes sort before longer values.</summary>
    /// <param name="output">Destination.</param>
    /// <param name="payload">Ascending bytes.</param>
    /// <param name="descending">Whether to reverse byte order.</param>
    private static void AppendPayload(List<byte> output, byte[] payload, bool descending)
    {
        foreach (var item in payload)
        {
            const int shift = 4;
            const int mask = 15;
            var high = (byte)((item >> shift) + 1);
            var low = (byte)((item & mask) + 1);
            output.Add(descending ? (byte)~high : high);
            output.Add(descending ? (byte)~low : low);
        }

        output.Add(descending ? byte.MaxValue : byte.MinValue);
    }

    /// <summary>Normalizes supported comparison domains without culture dependent formatting.</summary>
    /// <param name="value">Non-null scalar.</param>
    /// <returns>Ascending scalar bytes.</returns>
    /// <exception cref="InvalidOperationException">Unsupported scalar type.</exception>
    private static byte[] Payload(object value)
    {
        if (SqlComparison.IsNumber(value))
        {
            return Number(value);
        }

        return SqlComparison.PromoteDate(value) switch
        {
            string text => Encoding.UTF8.GetBytes(text),
            Blob blob => blob.Bytes.ToArray(),
            bool flag => [flag ? (byte)1 : (byte)0],
            DateTime time => Number(time.Ticks),
            DateTimeOffset offset => Number(offset.UtcTicks),
            TimeOnly time => Number(time.Ticks),
            TimeSpan span => Number(span.Ticks),
            Interval interval => Number(interval.Magnitude),
            _ => throw new InvalidOperationException("CREATE_SORT_KEY does not support this value type."),
        };
    }

    /// <summary>Encodes normalized numbers including infinities and NaN.</summary>
    /// <param name="value">Numeric scalar.</param>
    /// <returns>Fixed width signed magnitude shifted into unsigned order.</returns>
    private static byte[] Number(object value)
    {
        BigInteger integer;
        if (value is float or double)
        {
            var real = Convert.ToDouble(value, CultureInfo.InvariantCulture);
            if (!double.IsFinite(real))
            {
                return [Nonfinite(real)];
            }

            integer = real <= (double)decimal.MinValue || real >= (double)decimal.MaxValue
                ? new BigInteger(real) * Scale
                : DecimalInteger(Convert.ToDecimal(value, CultureInfo.InvariantCulture));
        }
        else
        {
            integer = value is Int128 wide ? (BigInteger)wide * Scale : DecimalInteger(Convert.ToDecimal(value, CultureInfo.InvariantCulture));
        }

        const int BitsPerByte = 8;
        var bytes = new byte[NumericWidth + 1];
        bytes[0] = 1;
        integer += BigInteger.One << ((NumericWidth * BitsPerByte) - 1);
        var payload = integer.ToByteArray(true, true);
        payload.CopyTo(bytes, bytes.Length - payload.Length);
        return bytes;
    }

    /// <summary>Orders nonfinite categories around finite numbers.</summary>
    /// <param name="value">Nonfinite floating value.</param>
    /// <returns>Category byte.</returns>
    private static byte Nonfinite(double value)
    {
        const byte nan = 4;
        const byte infinity = 3;
        if (double.IsNaN(value))
        {
            return nan;
        }

        return value > 0 ? infinity : byte.MinValue;
    }

    /// <summary>Scales decimal digits exactly, preserving trailing-zero equivalence.</summary>
    /// <param name="value">Decimal number.</param>
    /// <returns>Integer at the shared scale.</returns>
    private static BigInteger DecimalInteger(decimal value)
    {
        var parts = decimal.GetBits(value);
        const int word = 32;
        const int scaleShift = 16;
        const int scaleMask = 255;
        const int precision = 28;
        var integer = (BigInteger)(uint)parts[0] + ((BigInteger)(uint)parts[1] << word) + ((BigInteger)(uint)parts[2] << (word * Pair));
        integer *= BigInteger.Pow(Radix, precision - ((parts[3] >> scaleShift) & scaleMask));
        return parts[3] < 0 ? -integer : integer;
    }
}
