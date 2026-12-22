// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text;

namespace ReactiveDB;

/// <summary>Reads Apache ORC column data.</summary>
public static partial class OrcFile
{
    /// <summary>The binary ORC type identifier.</summary>
    private const int BinaryTextKind = 8;

    /// <summary>The DATA stream identifier.</summary>
    private const int TextDataStream = 1;

    /// <summary>The LENGTH stream identifier.</summary>
    private const int TextLengthStream = 2;

    /// <summary>The DICTIONARY_DATA stream identifier.</summary>
    private const int TextDictionaryStream = 3;

    /// <summary>Strict decoder for all ORC strings.</summary>
    private static readonly UTF8Encoding StrictText = new(false, true);

    /// <summary>Reads a string without substituting invalid characters.</summary>
    /// <param name="bytes">Encoded bytes.</param>
    /// <returns>Decoded text.</returns>
    /// <exception cref="FormatException">Malformed UTF-8.</exception>
    private static string DecodeString(ReadOnlySpan<byte> bytes)
    {
        try
        {
            return StrictText.GetString(bytes);
        }
        catch (DecoderFallbackException exception)
        {
            throw new FormatException("Invalid UTF-8 text.", exception);
        }
    }

    /// <summary>Decodes text or binary values with validated lengths and dictionary references.</summary>
    /// <param name="kind">The ORC type identifier.</param>
    /// <param name="streams">The column streams and encoding.</param>
    /// <param name="count">The number of non-null values.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The decoded values.</returns>
    /// <exception cref="FormatException">Binary dictionary encoding is invalid.</exception>
    private static object?[] TextValues(int kind, ColumnStreams streams, int count, CancellationToken token)
    {
        if (kind == BinaryTextKind && streams.DictionaryEncoded)
        {
            throw new FormatException("Invalid binary dictionary encoding.");
        }

        var dictionary = streams.DictionaryEncoded;
        var lengths = Integers(streams.Get(TextLengthStream), dictionary ? streams.DictionarySize : count, false, streams.V2, token);
        var data = streams.Get(dictionary ? TextDictionaryStream : TextDataStream);
        var decoded = DecodeTextEntries(kind, lengths, data, token);
        return dictionary ? ResolveTextDictionary(streams, count, decoded, token) : decoded;
    }

    /// <summary>Decodes length-prefixed dictionary or direct entries.</summary>
    /// <param name="kind">The ORC type.</param>
    /// <param name="lengths">Entry lengths.</param>
    /// <param name="data">Encoded bytes.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Decoded entries.</returns>
    /// <exception cref="FormatException">Invalid length or UTF-8 encoding.</exception>
    private static object?[] DecodeTextEntries(int kind, long[] lengths, ReadOnlySpan<byte> data, CancellationToken token)
    {
        var decoded = new object?[lengths.Length];
        var offset = 0;
        for (var i = 0; i < lengths.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var length = lengths[i];
            if (length < 0 || length > data.Length - offset)
            {
                throw new FormatException("Text length exceeds its stream.");
            }

            var value = data.Slice(offset, (int)length);
            decoded[i] = kind == BinaryTextKind ? value.ToArray() : DecodeString(value);

            offset += (int)length;
        }

        if (offset != data.Length)
        {
            throw new FormatException("Trailing text stream bytes.");
        }

        return decoded;
    }

    /// <summary>Resolves dictionary references without decoding entries again.</summary>
    /// <param name="streams">Column streams.</param>
    /// <param name="count">Value count.</param>
    /// <param name="decoded">Decoded dictionary entries.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Resolved values.</returns>
    /// <exception cref="FormatException">A dictionary reference is invalid.</exception>
    private static object?[] ResolveTextDictionary(ColumnStreams streams, int count, object?[] decoded, CancellationToken token)
    {
        var indexes = Integers(streams.Get(TextDataStream), count, false, streams.V2, token);
        var result = new object?[count];
        for (var i = 0; i < count; i++)
        {
            token.ThrowIfCancellationRequested();
            var index = indexes[i];
            if (index < 0 || index >= decoded.Length)
            {
                throw new FormatException("Text dictionary index is out of bounds.");
            }

            result[i] = decoded[(int)index];
        }

        return result;
    }
}
