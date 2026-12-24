// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB;

/// <summary>Reads and writes Avro big-decimal logical values.</summary>
public static partial class AvroFile
{
    /// <summary>Binds big-decimal only to its supported physical byte type.</summary>
    /// <param name="kind">Physical Avro type.</param>
    /// <returns>The logical conversion, or null for an incompatible type.</returns>
    private static Logical? BigDecimalLogical(string kind) =>
        kind == "bytes"
            ? CodecFor(
                Bytes,
                static value => DecodeBigDecimal(value),
                static value => value is AvroDecimal number
                    ? EncodeBigDecimal(number)
                    : throw new InvalidDataException("Avro big-decimal requires an AvroDecimal value."))
            : null;

    /// <summary>Decodes an Avro bytes-encoded signed integer followed by an Avro int scale.</summary>
    /// <param name="payload">Physical byte payload.</param>
    /// <returns>An exact unscaled value and scale.</returns>
    /// <exception cref="InvalidDataException">The payload is malformed or truncated.</exception>
    private static AvroDecimal DecodeBigDecimal(byte[] payload)
    {
        using var input = new MemoryStream(payload, false);
        try
        {
            var count = ByteCount(Long(input, CancellationToken.None));
            if (count == 0 || count > input.Length - input.Position)
            {
                throw new InvalidDataException("Invalid Avro big-decimal integer length.");
            }

            var offset = checked((int)input.Position);
            var number = new BigInteger(payload.AsSpan(offset, count), isUnsigned: false, isBigEndian: true);
            input.Position += count;
            var scale = Integer(input, CancellationToken.None);
            if (input.Position != input.Length)
            {
                throw new InvalidDataException("Invalid Avro big-decimal trailing bytes.");
            }

            return new(number, scale);
        }
        catch (EndOfStreamException error)
        {
            throw new InvalidDataException("Truncated Avro big-decimal payload.", error);
        }
    }

    /// <summary>Encodes a signed big-endian integer and a per-value scale.</summary>
    /// <param name="number">An <see cref="AvroDecimal"/> value.</param>
    /// <returns>A bounded physical bytes payload.</returns>
    /// <exception cref="InvalidDataException">The value exceeds the byte limit.</exception>
    private static byte[] EncodeBigDecimal(AvroDecimal number)
    {
        var count = number.UnscaledValue.GetByteCount();
        var length = (long)BigDecimalVarintSize(count) + count + BigDecimalVarintSize(number.Scale);
        var payload = new byte[ByteCount(length)];
        using var output = new MemoryStream(payload, true);
        WriteLong(output, count);
        var destination = payload.AsSpan(checked((int)output.Position), count);

        // The span is exactly GetByteCount() bytes for the same signed representation.
        _ = number.UnscaledValue.TryWriteBytes(destination, out var written, isUnsigned: false, isBigEndian: true);
        output.Position += written;
        WriteLong(output, number.Scale);
        return payload;
    }

    /// <summary>Counts bytes in a signed zigzag variable-length integer.</summary>
    /// <param name="value">Signed Avro integer.</param>
    /// <returns>Encoded byte count.</returns>
    private static int BigDecimalVarintSize(long value)
    {
        var encoded = unchecked((ulong)((value << 1) ^ (value >> LastShift)));
        var count = 1;
        while (encoded > PayloadMask)
        {
            encoded >>= VarintBits;
            count++;
        }

        return count;
    }
}
