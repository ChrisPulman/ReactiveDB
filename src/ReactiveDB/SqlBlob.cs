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

    /// <summary>Single-argument binary functions.</summary>
    private static readonly FrozenDictionary<string, Func<object, object>> Functions = new Dictionary<string, Func<object, object>>(StringComparer.Ordinal)
    {
        ["SHA256"] = SqlSha256.Hash,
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
        ["OCTET_LENGTH"] = static value => (long)Bytes(value).Length,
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
        if (!Functions.TryGetValue(name, out var operation))
        {
            return null;
        }

        if (args.Count != 1)
        {
            throw new FormatException("Binary conversion requires one argument.");
        }

        return row => args[0](row) is { } value ? operation(value) : null;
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
