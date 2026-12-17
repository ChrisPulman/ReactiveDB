// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;

namespace ReactiveDB;

/// <summary>Hexadecimal scalar conversions.</summary>
internal static class SqlHexCodec
{
    /// <summary>Strict UTF-8 encoder.</summary>
    private static readonly UTF8Encoding Utf8 = new(false, true);

    /// <summary>Formats integers or UTF-8 and binary bytes.</summary>
    /// <param name="value">Input operand.</param>
    /// <returns>Converted value.</returns>
    /// <exception cref="FormatException">Invalid operand.</exception>
    internal static object Format(object value) => value switch
    {
        string text => Convert.ToHexString(Utf8.GetBytes(text)),
        Blob or byte[] => Convert.ToHexString(SqlBlob.Bytes(value)),
        sbyte or byte or short or ushort or int or uint or long => Convert.ToInt64(value, CultureInfo.InvariantCulture).ToString("X", CultureInfo.InvariantCulture),
        ulong number => number.ToString("X", CultureInfo.InvariantCulture),
        Int128 number => number.ToString("X", CultureInfo.InvariantCulture),
        UInt128 number => number.ToString("X", CultureInfo.InvariantCulture),
        _ => throw new FormatException("Expected text, binary data, or an integer."),
    };

    /// <summary>Parses hexadecimal bytes, accepting an initial single digit.</summary>
    /// <param name="value">Input operand.</param>
    /// <returns>Converted value.</returns>
    /// <exception cref="FormatException">Invalid operand.</exception>
    internal static object Parse(object value)
    {
        if (value is not string text)
        {
            throw new FormatException("Expected hexadecimal text.");
        }

        const int digitsPerByte = 2;
        return new Blob(Convert.FromHexString(text.Length % digitsPerByte == 0 ? text : $"0{text}"));
    }
}
