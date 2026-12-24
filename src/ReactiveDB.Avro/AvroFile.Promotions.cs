// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB;

/// <summary>Resolves compatible Avro primitive promotions.</summary>
public static partial class AvroFile
{
    /// <summary>Compiles a reader for compatible differing primitive kinds.</summary>
    /// <param name="writer">Writer schema node.</param>
    /// <param name="reader">Reader schema node.</param>
    /// <returns>A node that decodes the writer value as the promoted reader type.</returns>
    /// <exception cref="InvalidDataException">The primitive types cannot be promoted.</exception>
    private static Node? Promotion(Node writer, Node reader)
    {
        Func<Stream, CancellationToken, object?>? decode = (writer.Kind, reader.Kind) switch
        {
            ("int", "long") => static (source, token) => (long)Integer(source, token),
            ("int", "float") => static (source, token) => (float)Integer(source, token),
            ("int", "double") => static (source, token) => (double)Integer(source, token),
            ("long", "float") => static (source, token) => (float)Long(source, token),
            ("long", "double") => static (source, token) => (double)Long(source, token),
            ("float", "double") => static (source, token) => (double)(float)Decoders["float"](source, token)!,
            ("string", "bytes") => static (source, token) => PromotedText(source, false, token),
            ("bytes", "string") => static (source, token) => PromotedText(source, true, token),
            _ => null,
        };
        if (decode is null)
        {
            return null;
        }

        return reader.Conversion is { } conversion
            ? new(reader.Kind) { Reader = (source, token) => conversion.ConvertValue(decode(source, token)!) }
            : new(reader.Kind) { Reader = decode };
    }

    /// <summary>Reads a string or bytes promotion with strict UTF-8 validation.</summary>
    /// <param name="source">Encoded writer value.</param>
    /// <param name="asString">Whether to return a string instead of bytes.</param>
    /// <param name="token">Cancellation signal.</param>
    /// <returns>The promoted value.</returns>
    /// <exception cref="InvalidDataException">The encoded bytes are not valid UTF-8.</exception>
    private static object PromotedText(Stream source, bool asString, CancellationToken token)
    {
        var bytes = Bytes(source, token);
        try
        {
            if (asString)
            {
                return Utf8.GetString(bytes);
            }

            _ = Utf8.GetCharCount(bytes);
            return bytes;
        }
        catch (DecoderFallbackException error)
        {
            throw new InvalidDataException("Invalid Avro string encoding.", error);
        }
    }
}
