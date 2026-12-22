// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Reads Apache ORC stripe streams.</summary>
public static partial class OrcFile
{
    /// <summary>Loads the stripe directory before fetching any selected column data.</summary>
    /// <param name="source">Seekable file.</param>
    /// <param name="stripe">Validated stripe location.</param>
    /// <param name="columns">Schema column count.</param>
    /// <param name="included">Physical columns to read, or null for all.</param>
    /// <param name="limits">Compression and expansion budget.</param>
    /// <param name="token">Cancellation signal.</param>
    /// <returns>Available streams by column.</returns>
    /// <exception cref="FormatException">The decoded data exceeds the budget.</exception>
    private static async ValueTask<ColumnStreams[]> ReadStripeAsync(
        Stream source,
        OrcStripe stripe,
        int columns,
        bool[]? included,
        (Compression Compression, int Budget) limits,
        CancellationToken token)
    {
        var offset = (long)stripe.Offset;
        var indexBytes = (int)stripe.IndexLength;
        var dataBytes = (int)stripe.DataLength;
        var tail = await RangeAsync(source, offset + indexBytes + dataBytes, (int)stripe.FooterLength, token).ConfigureAwait(false);
        var footer = Parse(Expand(tail, limits.Compression, MaxStreamBytes, token).Span);
        var zone = footer.TryGetValue(ThirdField, out var encoded) ? DecodeString(Bytes(encoded[^1])) : null;
        var result = ParseStripeEncodings(Values(footer, SecondField), columns, zone, token);
        var segments = Descriptors(indexBytes, dataBytes, columns, included, footer, token);
        var remaining = limits.Budget;
        var next = 0;
        while (next < segments.Count)
        {
            token.ThrowIfCancellationRequested();
            var first = next;
            var start = segments[first].Start;
            var end = segments[first].End;
            next++;
            while (next < segments.Count && segments[next].Start == end)
            {
                end = segments[next].End;
                next++;
            }

            var bytes = await RangeAsync(source, offset + start, end - start, token).ConfigureAwait(false);
            for (var index = first; index < next; index++)
            {
                token.ThrowIfCancellationRequested();
                var segment = segments[index];
                var input = bytes.AsMemory(segment.Start - start, segment.End - segment.Start);
                var expanded = Expand(input, limits.Compression, remaining, token);
                remaining -= expanded.Length;
                if (remaining < 0)
                {
                    throw new FormatException("ORC column streams exceed the stripe byte limit.");
                }

                result[segment.Column].Streams.Add(segment.Kind, expanded);
            }
        }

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

    /// <summary>Validates every descriptor and retains only required data ranges.</summary>
    /// <param name="indexBytes">Index bytes.</param>
    /// <param name="dataBytes">Data bytes.</param>
    /// <param name="columns">Directory width.</param>
    /// <param name="included">Optional physical column mask.</param>
    /// <param name="footer">Stripe footer.</param>
    /// <param name="token">Cancellation signal.</param>
    /// <returns>Selected streams in physical order.</returns>
    /// <exception cref="FormatException">Invalid or incomplete stream directory.</exception>
    private static List<(int Start, int End, int Column, int Kind)> Descriptors(
        int indexBytes,
        int dataBytes,
        int columns,
        bool[]? included,
        Dictionary<int, List<object>> footer,
        CancellationToken token)
    {
        const int streamsField = 1;
        const int encodingsField = 2;
        const int lengthField = 3;
        const int bloomUtf8Kind = 8;
        var segments = new List<(int, int, int, int)>();
        var position = 0;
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
            if (DataRegion(kind, position, end, indexBytes) && (included is null || included[(int)column]))
            {
                segments.Add((position, end, (int)column, (int)kind));
            }

            position = end;
        }

        if (position != indexBytes + dataBytes)
        {
            throw new FormatException("ORC streams do not cover the stripe regions.");
        }

        return segments;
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
