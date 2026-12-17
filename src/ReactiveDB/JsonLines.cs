// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace ReactiveDB;

/// <summary>Streams UTF-8 newline-delimited JSON without reflection.</summary>
public static class JsonLines
{
    /// <summary>Initial buffering capacity.</summary>
    private const int BufferSize = 4096;

    /// <summary>Geometric growth factor.</summary>
    private const int GrowthFactor = 2;

    /// <summary>UTF-8 newline byte.</summary>
    private const byte LineFeed = 10;

    /// <summary>Reusable newline bytes.</summary>
    private static readonly byte[] Terminator = [LineFeed];

    /// <summary>Reads records with a bounded per-record byte buffer. Blank lines are invalid JSON.</summary>
    /// <typeparam name="T">Record type.</typeparam>
    /// <param name="stream">Readable stream, left open.</param>
    /// <param name="typeInfo">Explicit serialization metadata.</param>
    /// <param name="maxRecordBytes">Maximum bytes before each newline.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Deserialized records, including JSON null values.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The limit is invalid.</exception>
    public static IAsyncEnumerable<T?> ReadAsync<T>(Stream stream, JsonTypeInfo<T> typeInfo, int maxRecordBytes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(typeInfo);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxRecordBytes);
        return ReadCore(stream, typeInfo, maxRecordBytes, cancellationToken);
    }

    /// <summary>Writes compact UTF-8 JSON records followed by LF, leaving the stream open.</summary>
    /// <typeparam name="T">Record type.</typeparam>
    /// <param name="stream">Writable stream.</param>
    /// <param name="records">Records to serialize.</param>
    /// <param name="typeInfo">Explicit metadata with indentation disabled.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>Completion of the streaming write.</returns>
    /// <exception cref="ArgumentNullException">An argument is null.</exception>
    /// <exception cref="ArgumentException">Metadata enables indentation.</exception>
    public static async Task WriteAsync<T>(Stream stream, IAsyncEnumerable<T> records, JsonTypeInfo<T> typeInfo, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(stream);
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(typeInfo);
        if (typeInfo.Options.WriteIndented)
        {
            throw new ArgumentException("JSON lines require compact serialization metadata.", nameof(typeInfo));
        }

        await using var cursor = records.GetAsyncEnumerator(cancellationToken);
        while (await cursor.MoveNextAsync().ConfigureAwait(false))
        {
            await JsonSerializer.SerializeAsync(stream, cursor.Current, typeInfo, cancellationToken).ConfigureAwait(false);
            await stream.WriteAsync(Terminator, cancellationToken).ConfigureAwait(false);
        }
    }

    /// <inheritdoc cref="ReadAsync{T}"/>
    private static async IAsyncEnumerable<T?> ReadCore<T>(Stream stream, JsonTypeInfo<T> typeInfo, int maxRecordBytes, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var record = Array.Empty<byte>();
        var input = new byte[BufferSize];
        var length = 0;
        int count;
        while ((count = await stream.ReadAsync(input, cancellationToken).ConfigureAwait(false)) != 0)
        {
            var offset = 0;
            while (offset < count)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var newline = input.AsSpan(offset, count - offset).IndexOf(LineFeed);
                if (newline < 0)
                {
                    AppendRecord(ref record, ref length, input.AsSpan(offset, count - offset), maxRecordBytes);
                    break;
                }

                yield return ParseRecord(ref record, ref length, input.AsSpan(offset, newline), maxRecordBytes, typeInfo);
                offset += newline + 1;
            }
        }

        if (length != 0)
        {
            yield return JsonSerializer.Deserialize(record.AsSpan(0, length), typeInfo);
        }
    }

    /// <summary>Parses a complete line and resets the buffered length.</summary>
    /// <typeparam name="T">Value type.</typeparam>
    /// <param name="record">Record buffer.</param>
    /// <param name="length">Buffered length.</param>
    /// <param name="segment">Final segment.</param>
    /// <param name="limit">Record limit.</param>
    /// <param name="typeInfo">Serialization metadata.</param>
    /// <returns>The parsed value.</returns>
    private static T? ParseRecord<T>(ref byte[] record, ref int length, ReadOnlySpan<byte> segment, int limit, JsonTypeInfo<T> typeInfo)
    {
        if (length == 0)
        {
            ValidateLength(segment.Length, limit);
            return JsonSerializer.Deserialize(segment, typeInfo);
        }

        AppendRecord(ref record, ref length, segment, limit);
        var value = JsonSerializer.Deserialize(record.AsSpan(0, length), typeInfo);
        length = 0;
        return value;
    }

    /// <summary>Appends a segment within the record limit.</summary>
    /// <param name="record">Record buffer.</param>
    /// <param name="length">Buffered length.</param>
    /// <param name="segment">Bytes to append.</param>
    /// <param name="limit">Record limit.</param>
    private static void AppendRecord(ref byte[] record, ref int length, ReadOnlySpan<byte> segment, int limit)
    {
        ValidateLength(segment.Length, limit - length);
        GrowRecord(ref record, length + segment.Length, limit);
        segment.CopyTo(record.AsSpan(length));
        length += segment.Length;
    }

    /// <summary>Validates remaining record capacity.</summary>
    /// <param name="length">Segment length.</param>
    /// <param name="remaining">Remaining capacity.</param>
    /// <exception cref="JsonException">The record exceeds its limit.</exception>
    private static void ValidateLength(int length, int remaining)
    {
        if (length > remaining)
        {
            throw new JsonException("JSON line exceeds the configured byte limit.");
        }
    }

    /// <summary>Grows a full record buffer within its configured limit.</summary>
    /// <param name="record">Current buffer.</param>
    /// <param name="length">Buffered bytes.</param>
    /// <param name="limit">Maximum capacity.</param>
    private static void GrowRecord(ref byte[] record, int length, int limit)
    {
        if (length > record.Length)
        {
            Array.Resize(ref record, (int)Math.Min(Math.Max(Math.Max((long)record.Length * GrowthFactor, BufferSize), length), limit));
        }
    }
}
