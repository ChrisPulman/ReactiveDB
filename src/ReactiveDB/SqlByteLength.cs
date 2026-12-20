// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB;

/// <summary>Measures UTF-8 text and binary values without encoding allocations.</summary>
internal static class SqlByteLength
{
    /// <summary>Counts the encoded bytes in a string.</summary>
    /// <param name="value">Text value.</param>
    /// <returns>UTF-8 byte count as a 64-bit integer.</returns>
    /// <exception cref="FormatException">The value is not text.</exception>
    internal static long Text(object value) =>
        value is string text ? (long)Encoding.UTF8.GetByteCount(text) : throw new FormatException("Expected a text value.");

    /// <summary>Counts the bits in UTF-8 text.</summary>
    /// <param name="value">Text value.</param>
    /// <returns>Bit count as a 64-bit integer.</returns>
    internal static object Bits(object value)
    {
        const int bitsPerByte = 8;
        return value is BitString bits ? (long)bits.Length : Text(value) * bitsPerByte;
    }
}
