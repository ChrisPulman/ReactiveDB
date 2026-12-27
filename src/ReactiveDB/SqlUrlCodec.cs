// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;

namespace ReactiveDB;

/// <summary>Percent-encodes and decodes UTF-8 URL components.</summary>
internal static class SqlUrlCodec
{
    /// <summary>Strict UTF-8 transcoder.</summary>
    private static readonly UTF8Encoding Utf8 = new(false, true);

    /// <summary>Binds a URL function.</summary>
    /// <typeparam name="T">Row type.</typeparam>
    /// <param name="name">Function name.</param>
    /// <param name="args">Arguments.</param>
    /// <returns>The reader, or null when the function is not recognized.</returns>
    /// <exception cref="FormatException">The arity is invalid.</exception>
    internal static Func<T, object?>? Bind<T>(string name, List<Func<T, object?>> args)
    {
        if (name is not ("URL_ENCODE" or "URL_DECODE"))
        {
            return SqlPathFunctions.Bind(name, args);
        }

        if (args.Count != 1)
        {
            throw new FormatException("Invalid URL function arguments.");
        }

        return row => args[0](row) is { } value ? ConvertText(SqlMath.Text(value)!, name == "URL_ENCODE") : null;
    }

    /// <summary>Converts a URL component.</summary>
    /// <param name="text">Input text.</param>
    /// <param name="encode">Whether to encode.</param>
    /// <returns>Converted text.</returns>
    private static string ConvertText(string text, bool encode)
    {
        var bytes = Utf8.GetBytes(text);
        return encode ? Encode(bytes) : Decode(bytes);
    }

    /// <summary>Encodes bytes into a component.</summary>
    /// <param name="bytes">UTF-8 bytes.</param>
    /// <returns>Encoded text.</returns>
    private static string Encode(byte[] bytes)
    {
        var result = new StringBuilder();
        foreach (var b in bytes)
        {
            if (IsSafe(b))
            {
                _ = result.Append((char)b);
            }
            else
            {
                _ = result.Append('%').Append(b.ToString("X2", CultureInfo.InvariantCulture));
            }
        }

        return result.ToString();
    }

    /// <summary>Checks the unreserved ASCII set.</summary>
    /// <param name="b">Byte.</param>
    /// <returns>Whether it is unreserved.</returns>
    private static bool IsSafe(byte b) =>
        char.IsAsciiLetterOrDigit((char)b) || b is (byte)'-' or (byte)'_' or (byte)'.' or (byte)'~';

    /// <summary>Decodes escapes and validates UTF-8.</summary>
    /// <param name="bytes">Input bytes.</param>
    /// <returns>Decoded text.</returns>
    /// <exception cref="DecoderFallbackException">Malformed percent escape or invalid UTF-8.</exception>
    private static string Decode(byte[] bytes)
    {
        const int hexDigits = 2;
        var length = 0;
        for (var i = 0; i < bytes.Length; i++)
        {
            if (bytes[i] == '%')
            {
                if (bytes.Length - i <= hexDigits || !char.IsAsciiHexDigit((char)bytes[i + 1]) || !char.IsAsciiHexDigit((char)bytes[i + hexDigits]))
                {
                    throw new DecoderFallbackException("Invalid URL encoding. Expected two hexadecimal digits after '%'.");
                }

                bytes[length] = byte.Parse(bytes.AsSpan(i + 1, hexDigits), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                i += hexDigits;
            }
            else
            {
                bytes[length] = bytes[i];
            }

            length++;
        }

        return Utf8.GetString(bytes, 0, length);
    }
}
