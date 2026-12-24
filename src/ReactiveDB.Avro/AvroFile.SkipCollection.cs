// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Reads and writes Avro object container files.</summary>
public static partial class AvroFile
{
    /// <summary>Validates and skips array or map entries without constructing their values.</summary>
    /// <param name="source">Decoded in-memory input block.</param>
    /// <param name="schema">Array or map schema.</param>
    /// <param name="depth">Current collection nesting depth.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <exception cref="InvalidDataException">The collection is malformed or exceeds its limits.</exception>
    /// <exception cref="EndOfStreamException">The encoded collection is truncated.</exception>
    private static void SkipCollection(MemoryStream source, Node schema, int depth, CancellationToken token)
    {
        var keys = schema.Kind == "map" ? new HashSet<string>(StringComparer.Ordinal) : null;
        long total = 0;
        while (true)
        {
            token.ThrowIfCancellationRequested();
            var count = Long(source, token);
            if (count == 0)
            {
                return;
            }

            var sized = count < 0;
            count = Count(count);
            total += count;
            if (total > MaximumEntries)
            {
                throw new InvalidDataException("Avro collection exceeds the entry limit.");
            }

            var end = sized ? CollectionEnd(source, token) : -1;
            SkipCollectionEntries(source, schema.Element!, depth, count, keys, token);

            if (sized && source.Position != end)
            {
                throw new InvalidDataException("Avro collection block size does not match its contents.");
            }
        }
    }

    /// <summary>Validates and skips the entries in one collection block.</summary>
    /// <param name="source">Decoded in-memory input block.</param>
    /// <param name="element">Array element or map value schema.</param>
    /// <param name="depth">Current collection nesting depth.</param>
    /// <param name="count">Number of entries in the block.</param>
    /// <param name="keys">Map keys collected across blocks, or null for an array.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <exception cref="InvalidDataException">An entry is invalid or a map key is duplicated.</exception>
    private static void SkipCollectionEntries(MemoryStream source, Node element, int depth, long count, HashSet<string>? keys, CancellationToken token)
    {
        for (long index = 0; index < count; index++)
        {
            token.ThrowIfCancellationRequested();
            if (keys is not null && !keys.Add(Utf8.GetString(Bytes(source, token))))
            {
                throw new InvalidDataException("Duplicate Avro map key.");
            }

            SkipDatum(source, element, depth, token);
        }
    }

    /// <summary>Validates a sized collection block and calculates its endpoint.</summary>
    /// <param name="source">Decoded in-memory input block.</param>
    /// <param name="token">Execution cancellation.</param>
    /// <returns>The absolute position after the sized block.</returns>
    /// <exception cref="InvalidDataException">The declared size is invalid.</exception>
    /// <exception cref="EndOfStreamException">The declared block extends beyond the input.</exception>
    private static long CollectionEnd(MemoryStream source, CancellationToken token)
    {
        var size = ByteCount(Long(source, token));
        if (size > source.Length - source.Position)
        {
            throw new EndOfStreamException();
        }

        return source.Position + size;
    }
}
