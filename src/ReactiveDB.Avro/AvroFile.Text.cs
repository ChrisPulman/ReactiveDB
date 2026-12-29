// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB;

/// <content>Strict decoding of Avro strings.</content>
public static partial class AvroFile
{
    /// <summary>Error of a string that is not Unicode text.</summary>
    private const string InvalidText = "Invalid Avro string encoding.";

    /// <summary>Decodes a string of a file.</summary>
    /// <param name="bytes">Encoded string.</param>
    /// <returns>Text.</returns>
    /// <exception cref="InvalidDataException">The bytes are not UTF-8.</exception>
    private static string ReadText(byte[] bytes)
    {
        try
        {
            return Utf8.GetString(bytes);
        }
        catch (DecoderFallbackException error)
        {
            throw new InvalidDataException(InvalidText, error);
        }
    }

    /// <summary>Checks a string of a file without creating it.</summary>
    /// <param name="bytes">Encoded string.</param>
    /// <exception cref="InvalidDataException">The bytes are not UTF-8.</exception>
    private static void CheckText(ReadOnlySpan<byte> bytes)
    {
        try
        {
            _ = Utf8.GetCharCount(bytes);
        }
        catch (DecoderFallbackException error)
        {
            throw new InvalidDataException(InvalidText, error);
        }
    }
}
