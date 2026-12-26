// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;
using System.Text;

namespace ReactiveDB;

/// <summary>Binary conversions with strict UTF-8 validation.</summary>
internal static class SqlBlob
{
    /// <summary>Rejects malformed UTF-8 and unpaired UTF-16 surrogates.</summary>
    private static readonly UTF8Encoding Utf8 = new(false, true);

    /// <summary>Omits malformed UTF-8 sequences.</summary>
    private static readonly Encoding IgnoringUtf8 = Encoding.GetEncoding(Encoding.UTF8.CodePage, EncoderFallback.ExceptionFallback, new DecoderReplacementFallback(string.Empty));

    /// <summary>Single-argument binary functions.</summary>
    private static readonly FrozenDictionary<string, Func<object, object>> Functions = new Dictionary<string, Func<object, object>>(StringComparer.Ordinal)
    {
        ["SHA256"] = SqlSha256.Hash,
        ["SHA1"] = SqlSha1.Hash,
        ["MD5"] = SqlMd5.Hex,
        ["MD5_NUMBER"] = SqlMd5.Number,
        ["MD5_NUMBER_LOWER"] = SqlMd5.Lower,
        ["MD5_NUMBER_UPPER"] = SqlMd5.Upper,
        ["HEX"] = SqlHexCodec.Format,
        ["TO_HEX"] = SqlHexCodec.Format,
        ["UNHEX"] = SqlHexCodec.Parse,
        ["FROM_HEX"] = SqlHexCodec.Parse,
        ["BIN"] = BinaryDigits,
        ["TO_BINARY"] = BinaryDigits,
        ["ENCODE"] = static value => new Blob(Utf8.GetBytes(Text(value))),
        ["DECODE"] = static value => Utf8.GetString(Bytes(value)),
        ["OCTET_LENGTH"] = static value => value is BitString bits ? (long)bits.ByteCount : (long)Bytes(value).Length,
        ["BASE64"] = static value => Convert.ToBase64String(Bytes(value)),
        ["TO_BASE64"] = static value => Convert.ToBase64String(Bytes(value)),
        ["FROM_BASE64"] = static value => new Blob(Convert.FromBase64String(Text(value))),
    }.ToFrozenDictionary(StringComparer.Ordinal);

    /// <summary>Binds a binary conversion once per expression.</summary>
    /// <typeparam name="T">Input row.</typeparam>
    /// <param name="name">SQL function.</param>
    /// <param name="args">Operands.</param>
    /// <returns>Bound conversion or null for other functions.</returns>
    /// <exception cref="FormatException">Invalid arity.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (name == "DECODE" && args.Count == 2)
        {
            return row => args[0](row) is { } value && args[1](row) is { } mode ? Decode(value, mode) : null;
        }

        if (!Functions.TryGetValue(name, out var operation))
        {
            return null;
        }

        if (args.Count != 1)
        {
            throw new FormatException("Binary conversion requires one argument.");
        }

        return SqlProjectionReader<T>.Bind(row => args[0](row) is { } value ? operation(value) : null, name is "MD5" or "SHA256" ? "VARCHAR" : null);
    }

    /// <summary>Validates a binary operand.</summary>
    /// <param name="value">Input.</param>
    /// <returns>Bytes.</returns>
    /// <exception cref="FormatException">Wrong input kind.</exception>
    internal static ReadOnlySpan<byte> Bytes(object value) => value switch
    {
        Blob binary => binary.Bytes,
        byte[] bytes => bytes,
        _ => throw new FormatException("Expected a binary value."),
    };

    /// <summary>Decodes UTF-8 with the requested malformed sequence policy.</summary>
    /// <param name="value">Binary input.</param>
    /// <param name="mode">Strict, replace, or ignore.</param>
    /// <returns>The decoded text.</returns>
    /// <exception cref="FormatException">The policy is unsupported.</exception>
    private static string Decode(object value, object mode)
    {
        var policy = Text(mode).ToUpperInvariant();
        var encoding = policy switch
        {
            "STRICT" => Utf8,
            "REPLACE" or "IGNORE" => IgnoringUtf8,
            _ => throw new FormatException("DECODE requires strict, replace, or ignore error handling."),
        };
        return policy == "REPLACE" ? ReplaceInvalid(Bytes(value)) : encoding.GetString(Bytes(value));
    }

    /// <summary>Replaces every byte consumed by a malformed UTF-8 sequence.</summary>
    /// <param name="source">Input bytes.</param>
    /// <returns>Valid UTF-8 text.</returns>
    private static string ReplaceInvalid(ReadOnlySpan<byte> source)
    {
        const byte replacement = (byte)'?';
        var bytes = source.ToArray();
        for (var index = 0; index < bytes.Length; index++)
        {
            var first = bytes[index];
            if (first < 0x80)
            {
                continue;
            }

            var end = SequenceEnd(bytes, index);
            var segment = bytes.AsSpan(index, end - index + 1);
            if (Rune.DecodeFromUtf8(segment, out _, out _) != System.Buffers.OperationStatus.Done)
            {
                segment.Fill(replacement);
            }

            index = end;
        }

        return Utf8.GetString(bytes);
    }

    /// <summary>Finds the final byte consumed during UTF-8 validation.</summary>
    /// <param name="bytes">Input.</param>
    /// <param name="index">Leading byte position.</param>
    /// <returns>The final consumed position.</returns>
    private static int SequenceEnd(byte[] bytes, int index)
    {
        const int highNibbleShift = 4;
        const int twoBytes = 2;
        const int threeBytes = 3;
        const int fourBytes = 4;
        const int twoBytePrefix = 12;
        const int secondTwoBytePrefix = 13;
        const int threeBytePrefix = 14;
        const int fourBytePrefix = 15;
        const int maximumLeadingByte = 0xF8;
        const int continuationMask = 0xC0;
        const int continuationPrefix = 0x80;
        var count = (bytes[index] >> highNibbleShift) switch
        {
            twoBytePrefix or secondTwoBytePrefix => twoBytes,
            threeBytePrefix => threeBytes,
            fourBytePrefix when bytes[index] < maximumLeadingByte => fourBytes,
            _ => 1,
        };
        if (bytes.Length - index < count)
        {
            return index;
        }

        var end = index;
        for (var offset = 1; offset < count; offset++)
        {
            end++;
            if ((bytes[end] & continuationMask) != continuationPrefix)
            {
                break;
            }
        }

        return end;
    }

    /// <summary>Validates a text operand.</summary>
    /// <param name="value">Input.</param>
    /// <returns>Text.</returns>
    /// <exception cref="FormatException">Wrong input kind.</exception>
    private static string Text(object value) => value as string ?? throw new FormatException("Expected a text value.");

    /// <summary>Formats bytes or integer values as binary digits.</summary>
    /// <param name="value">Text, binary data, or an integer.</param>
    /// <returns>The binary representation.</returns>
    /// <exception cref="FormatException">Unsupported operand.</exception>
    private static string BinaryDigits(object value)
    {
        const int radix = 2;
        const int bitsPerByte = 8;
        if (value is string text)
        {
            return string.Create(checked(Utf8.GetByteCount(text) * bitsPerByte), text, static (destination, source) =>
            {
                const int maximumSequence = 4;
                Span<byte> encoded = stackalloc byte[maximumSequence];
                foreach (var rune in source.EnumerateRunes())
                {
                    var count = rune.EncodeToUtf8(encoded);
                    WriteDigits(destination, encoded[..count]);
                    destination = destination[(count * bitsPerByte)..];
                }
            });
        }

        if (value is Blob or byte[])
        {
            var bytes = Bytes(value);
            return string.Create(checked(bytes.Length * bitsPerByte), bytes, WriteDigits);
        }

        return value switch
        {
            sbyte number => Convert.ToString((long)number, radix),
            byte number => Convert.ToString((long)number, radix),
            short number => Convert.ToString((long)number, radix),
            ushort number => Convert.ToString((long)number, radix),
            int number => Convert.ToString((long)number, radix),
            uint number => Convert.ToString((long)number, radix),
            long number => Convert.ToString(number, radix),
            ulong number => Convert.ToString(unchecked((long)number), radix),
            Int128 number => number.ToString("B", System.Globalization.CultureInfo.InvariantCulture),
            UInt128 number => number.ToString("B", System.Globalization.CultureInfo.InvariantCulture),
            _ => throw new FormatException("Expected text, binary data, or an integer."),
        };
    }

    /// <summary>Writes eight high-to-low digits for each source byte.</summary>
    /// <param name="destination">Binary character output.</param>
    /// <param name="source">Bytes to format.</param>
    private static void WriteDigits(Span<char> destination, ReadOnlySpan<byte> source)
    {
        const int highBit = 7;
        var position = 0;
        foreach (var item in source)
        {
            for (var bit = highBit; bit >= 0; bit--)
            {
                destination[position] = (char)('0' + ((item >> bit) & 1));
                position++;
            }
        }
    }
}
