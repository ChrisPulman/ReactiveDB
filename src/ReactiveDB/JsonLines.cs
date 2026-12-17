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
        var record = new byte[maxRecordBytes];
        var input = new byte[4096];
        var length = 0;
        int count;
        while ((count = await stream.ReadAsync(input, cancellationToken).ConfigureAwait(false)) != 0)
        {
            for (var i = 0; i < count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (input[i] == LineFeed)
                {
                    yield return JsonSerializer.Deserialize(record.AsSpan(0, length), typeInfo);
                    length = 0;
                }
                else
                {
                    if (length == maxRecordBytes)
                    {
                        throw new JsonException("JSON line exceeds the configured byte limit.");
                    }

                    record[length] = input[i];
                    length++;
                }
            }
        }

        if (length != 0)
        {
            yield return JsonSerializer.Deserialize(record.AsSpan(0, length), typeInfo);
        }
    }
}
