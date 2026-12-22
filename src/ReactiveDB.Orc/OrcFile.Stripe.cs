// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Reads Apache ORC stripe streams.</summary>
public static partial class OrcFile
{
    /// <summary>Parses a stripe footer and resolves its column streams.</summary>
    /// <param name="stripe">Index, data, and footer bytes.</param>
    /// <param name="indexBytes">Index region length.</param>
    /// <param name="dataBytes">Data region length.</param>
    /// <param name="columns">Schema column count.</param>
    /// <param name="limits">Compression settings and decoded data limit.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Streams and encodings for each column.</returns>
    private static ColumnStreams[] ParseStripe(ReadOnlyMemory<byte> stripe, int indexBytes, int dataBytes, int columns, (Compression Compression, int Budget) limits, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var footer = Parse(Expand(stripe[(indexBytes + dataBytes)..], limits.Compression, MaxStreamBytes, token).Span);
        var zone = footer.TryGetValue(ThirdField, out var encoded) ? DecodeString(Bytes(encoded[^1])) : null;
        var result = ParseStripeEncodings(Values(footer, SecondField), columns, zone, token);
        ReadStripeStreams(stripe, indexBytes, dataBytes, limits, footer, result, token);
        return result;
    }

    /// <summary>Parses column encoding descriptors.</summary>
    /// <param name="encodings">Encoding messages.</param>
    /// <param name="columns">Schema column count.</param>
    /// <param name="zone">Optional stripe time zone.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>Initialized columns.</returns>
    /// <exception cref="FormatException">Invalid encoding.</exception>
    private static ColumnStreams[] ParseStripeEncodings(List<object> encodings, int columns, string? zone, CancellationToken token)
    {
        const int streamsField = 1;
        const int encodingsField = 2;
        const int maximumEncoding = 3;
        if (encodings.Count != columns)
        {
            throw new FormatException("ORC stripe encoding count does not match the schema.");
        }

        var result = new ColumnStreams[columns];
        for (var column = 0; column < columns; column++)
        {
            token.ThrowIfCancellationRequested();
            var encoding = Parse(Bytes(encodings[column]));
            var kind = Number(encoding, streamsField);
            var size = Number(encoding, encodingsField);
            if (kind > maximumEncoding || size > MaxValues)
            {
                throw new FormatException("Invalid ORC column encoding.");
            }

            result[column] = new ColumnStreams { WriterTimeZone = zone, Encoding = (int)kind, DictionarySize = (int)size };
        }

        return result;
    }

    /// <summary>Resolves and validates stream regions.</summary>
    /// <param name="stripe">Stripe bytes.</param>
    /// <param name="indexBytes">Index length.</param>
    /// <param name="dataBytes">Data length.</param>
    /// <param name="limits">Compression settings and decoded data limit.</param>
    /// <param name="footer">Footer fields.</param>
    /// <param name="result">Destination columns.</param>
    /// <param name="token">Cancellation token.</param>
    /// <exception cref="FormatException">Malformed streams.</exception>
    private static void ReadStripeStreams(
        ReadOnlyMemory<byte> stripe,
        int indexBytes,
        int dataBytes,
        (Compression Compression, int Budget) limits,
        Dictionary<int, List<object>> footer,
        ColumnStreams[] result,
        CancellationToken token)
    {
        const int streamsField = 1;
        const int encodingsField = 2;
        const int lengthField = 3;
        const int bloomUtf8Kind = 8;
        var columns = result.Length;
        var position = 0;
        var remaining = limits.Budget;
        var seen = new HashSet<(int Column, int Kind)>();
        foreach (var item in Values(footer, streamsField))
        {
            token.ThrowIfCancellationRequested();
            var stream = Parse(Bytes(item));
            var kind = Number(stream, streamsField);
            var column = Number(stream, encodingsField);
            var length = Number(stream, lengthField);
            if (column >= (ulong)columns || kind > bloomUtf8Kind || length > (ulong)(indexBytes + dataBytes - position))
            {
                throw new FormatException("Invalid ORC stream descriptor.");
            }

            if (!seen.Add(((int)column, (int)kind)))
            {
                throw new FormatException("Duplicate ORC column stream.");
            }

            var end = position + (int)length;
            if (DataRegion(kind, position, end, indexBytes))
            {
                var expanded = Expand(stripe.Slice(position, (int)length), limits.Compression, remaining, token);
                remaining -= expanded.Length;
                if (remaining < 0)
                {
                    throw new FormatException("ORC column streams exceed the stripe byte limit.");
                }

                result[(int)column].Streams.Add((int)kind, expanded);
            }

            position = end;
        }

        if (position != indexBytes + dataBytes)
        {
            throw new FormatException("ORC streams do not cover the stripe regions.");
        }
    }

    /// <summary>Validates each stream against its declared stripe region.</summary>
    /// <param name="kind">Stream identifier.</param>
    /// <param name="start">First byte.</param>
    /// <param name="end">Exclusive end.</param>
    /// <param name="boundary">First data byte.</param>
    /// <returns>Whether this stream carries column data.</returns>
    /// <exception cref="FormatException">The stream crosses the region boundary.</exception>
    private static bool DataRegion(ulong kind, int start, int end, int boundary)
    {
        const int rowIndex = 6;
        var data = kind < rowIndex;
        if (data ? start < boundary : end > boundary)
        {
            throw new FormatException("ORC stream crosses its index or data region.");
        }

        return data;
    }
}
