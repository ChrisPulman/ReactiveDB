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
    /// <summary>Value and qualifier pair width.</summary>
    private const int Pair = 2;

    /// <summary>Decimal radix.</summary>
    private const int Radix = 10;

    /// <summary>Decimal fractional precision.</summary>
    private const int DecimalPrecision = SqlExactDecimal.MaximumPrecision;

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

        return row => Create(args, row);
    }

    /// <summary>Encodes independent column directions and null placement.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="args">Alternating value and qualifier readers.</param>
    /// <param name="row">Current row.</param>
    /// <returns>Owned SQL binary key.</returns>
    /// <exception cref="InvalidOperationException">Invalid qualifier or unsupported value.</exception>
    private static Blob Create<T>(List<Func<T, object?>> args, T row)
    {
        List<byte> output = [];
        for (var index = 0; index < args.Count; index += Pair)
        {
            Append(output, args[index](row), args[index + 1](row));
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
        AppendValue(output, value, qualifier.StartsWith("DESC", StringComparison.Ordinal));
    }

    /// <summary>Writes self delimiting scalar payloads without escaping fixed domains.</summary>
    /// <param name="output">Destination.</param>
    /// <param name="value">Non-null scalar.</param>
    /// <param name="descending">Reverse scalar order.</param>
    private static void AppendValue(List<byte> output, object value, bool descending)
    {
        if (value is BitString bits)
        {
            // A shorter prefix sorts first unless both values occupy the same packed bytes.
            // In that case the number of valid bits in the last byte breaks the tie.
            const int bitsPerByte = 8;
            AppendPayload(output, bits.Bytes, descending);
            var tail = (byte)(((bits.Length - 1) % bitsPerByte) + 1);
            output.Add(descending ? (byte)~tail : tail);
            return;
        }

        var payload = Payload(value);
        if (value is string or Blob)
        {
            AppendPayload(output, payload, descending);
            return;
        }

        foreach (var item in payload)
        {
            output.Add(descending ? (byte)~item : item);
        }
    }

    /// <summary>Escapes payload bytes so prefixes sort before longer values.</summary>
    /// <param name="output">Destination.</param>
    /// <param name="payload">Ascending bytes.</param>
    /// <param name="descending">Whether to reverse byte order.</param>
    private static void AppendPayload(List<byte> output, ReadOnlySpan<byte> payload, bool descending)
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
    /// <returns>Ordered sign, length and magnitude.</returns>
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

            if (SqlNumericKeys.Tiny(real))
            {
                var (mantissa, exponent) = SqlFloatingTail.Components(Math.Abs(real));
                var units = (mantissa * Scale) >> -exponent;
                return Magnitude(real < 0 ? -units : units, real);
            }

            integer = real <= (double)decimal.MinValue || real >= (double)decimal.MaxValue
                ? new BigInteger(real) * Scale
                : DecimalInteger(Convert.ToDecimal(value, CultureInfo.InvariantCulture));
        }
        else
        {
            var (coefficient, scale) = SqlExactDecimal.Parts(value);
            integer = SqlExactDecimal.Rescale(coefficient, scale, DecimalPrecision);
        }

        return Magnitude(integer);
    }

    /// <summary>Frames scaled integers with sign and ordered byte length.</summary>
    /// <param name="integer">Exact scaled number.</param>
    /// <param name="tiny">Original floating value below the decimal quantum, otherwise zero.</param>
    /// <returns>Self delimiting ordered scalar.</returns>
    private static byte[] Magnitude(BigInteger integer, double tiny = 0)
    {
        const long quantum = 10_000_000_000;
        const byte zero = 2;
        const byte positive = 3;
        if (integer.IsZero && tiny == 0)
        {
            return [zero];
        }

        var negative = integer.Sign < 0 || tiny < 0;
        var absolute = BigInteger.Abs(integer);
        var magnitude = absolute.ToByteArray(true, true);

        // Reserve the same suffix on exact values in this range so tuple boundaries are unambiguous.
        var bytes = new byte[magnitude.Length + Pair + (absolute < quantum ? sizeof(double) : 0)];
        if (tiny != 0)
        {
            System.Buffers.Binary.BinaryPrimitives.WriteDoubleBigEndian(bytes.AsSpan(magnitude.Length + Pair), Math.Abs(tiny));
        }

        bytes[0] = negative ? (byte)1 : positive;
        bytes[1] = (byte)magnitude.Length;
        magnitude.CopyTo(bytes, Pair);
        if (negative)
        {
            for (var index = 1; index < bytes.Length; index++)
            {
                bytes[index] = (byte)~bytes[index];
            }
        }

        return bytes;
    }

    /// <summary>Orders nonfinite categories around finite numbers.</summary>
    /// <param name="value">Nonfinite floating value.</param>
    /// <returns>Category byte.</returns>
    private static byte Nonfinite(double value)
    {
        const byte nan = 5;
        const byte infinity = 4;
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
        const int partCount = 4;
        Span<int> parts = stackalloc int[partCount];
        _ = decimal.GetBits(value, parts);
        const int word = 32;
        const int scaleShift = 16;
        const int scaleMask = 255;
        var integer = (BigInteger)(uint)parts[0] + ((BigInteger)(uint)parts[1] << word) + ((BigInteger)(uint)parts[2] << (word * Pair));
        integer *= SqlExactDecimal.Power(DecimalPrecision - ((parts[3] >> scaleShift) & scaleMask));
        return parts[3] < 0 ? -integer : integer;
    }
}
