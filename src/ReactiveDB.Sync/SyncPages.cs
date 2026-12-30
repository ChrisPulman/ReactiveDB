// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;

namespace ReactiveDB.Sync;

/// <summary>Names and payloads of the paged transfer. A position is part of the operation name, because V1 requests have no parameters.</summary>
internal static class SyncPages
{
    /// <summary>Largest number of changes in one page.</summary>
    internal const int MaximumChanges = 1024;

    /// <summary>Longest base name. The longest page name then has the 128 characters that V1 allows.</summary>
    internal const int MaximumName = 128 - 58;

    /// <summary>Largest payload, a little below the frame limit of V1.</summary>
    internal const int MaximumBytes = 1_048_000;

    /// <summary>Column of a complete history row.</summary>
    internal const string PayloadColumn = "payload";

    /// <summary>Column with the replica of a position.</summary>
    private const string ReplicaColumn = "replica";

    /// <summary>Column with the largest sequence of a replica.</summary>
    private const string LastColumn = "last";

    /// <summary>Names the query with the largest held sequence of each replica.</summary>
    /// <param name="operation">Base name.</param>
    /// <returns>Operation name.</returns>
    internal static string PositionsName(string operation) => $"{operation}.positions";

    /// <summary>Names the request for the changes of one replica after a position.</summary>
    /// <param name="operation">Base name.</param>
    /// <param name="replica">Origin of the changes.</param>
    /// <param name="position">Exclusive sequence.</param>
    /// <returns>Operation name.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static string PageName(string operation, Guid replica, long position) =>
        string.Create(CultureInfo.InvariantCulture, $"{operation}.page.{replica:N}.{position}");

    /// <summary>Reads the position from a request.</summary>
    /// <param name="operation">Base name.</param>
    /// <param name="name">Requested name.</param>
    /// <returns>Origin and exclusive sequence, or null for another operation.</returns>
    internal static (Guid Replica, long Position)? ParsePage(string operation, string name)
    {
        const int digits = 32;
        var prefix = $"{operation}.page.";
        if (!name.StartsWith(prefix, StringComparison.Ordinal) || name.Length < prefix.Length + digits + 1 || name[prefix.Length + digits] != '.')
        {
            return null;
        }

        return Guid.TryParseExact(name.AsSpan(prefix.Length, digits), "N", out var replica)
            && long.TryParse(name.AsSpan(prefix.Length + digits + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var position)
            ? (replica, position)
            : null;
    }

    /// <summary>Encodes the leading changes that fit into one response.</summary>
    /// <param name="changes">Changes of one replica in ascending sequence.</param>
    /// <returns>JSON array of changes.</returns>
    /// <exception cref="InvalidDataException">The first change does not fit into a response.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static byte[] Encode(IReadOnlyList<SyncChange> changes) =>
        EncodeRows(changes, static (writer, change) => JsonSerializer.Serialize(writer, change, SyncJson.Default.SyncChange), true);

    /// <summary>Encodes the complete history for a peer that does not know pages.</summary>
    /// <param name="changes">Complete history.</param>
    /// <returns>JSON array of rows.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static byte[] EncodeHistory(IReadOnlyCollection<SyncChange> changes) => EncodeHistory(changes, changes.Count);

    /// <summary>Checks the snapshot count before enumerating its values.</summary>
    /// <param name="changes">Snapshot values.</param>
    /// <param name="count">Snapshot count.</param>
    /// <returns>JSON array of rows.</returns>
    /// <exception cref="InvalidDataException">The history exceeds one response.</exception>
    internal static byte[] EncodeHistory(IEnumerable<SyncChange> changes, int count)
    {
        if (count > MaximumChanges)
        {
            throw TooLarge();
        }

        var payload = new ResponseBuffer();
        using var inner = new Utf8JsonWriter(payload);
        return EncodeRows(changes, (writer, change) =>
        {
            payload.Bytes.ResetWrittenCount();
            inner.Reset(payload);
            JsonSerializer.Serialize(inner, change, SyncJson.Default.SyncChange);
            inner.Flush();
            writer.WriteStartObject();
            writer.WritePropertyName(PayloadColumn);
            const int segment = 4096;
            var remaining = payload.Bytes.WrittenSpan;
            while (remaining.Length > segment)
            {
                writer.WriteStringValueSegment(remaining[..segment], false);
                remaining = remaining[segment..];
            }

            writer.WriteStringValueSegment(remaining, true);
            writer.WriteEndObject();
        });
    }

    /// <summary>Encodes the largest held sequence of each replica.</summary>
    /// <param name="origins">Held sequences.</param>
    /// <returns>JSON array of rows.</returns>
    /// <exception cref="InvalidDataException">There are too many replicas for one response.</exception>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static byte[] EncodePositions(IReadOnlyCollection<KeyValuePair<Guid, SyncOrigin>> origins) =>
        EncodeRows(origins, static (writer, origin) => WritePosition(writer, origin.Key, origin.Value.Last));

    /// <summary>Finds only the maxima in an older snapshot, without building a sequence index.</summary>
    /// <param name="changes">Immutable snapshot rows.</param>
    /// <param name="cancellationToken">Subscription cancellation.</param>
    /// <returns>Encoded positions.</returns>
    /// <exception cref="InvalidDataException">There are too many replicas for one response.</exception>
    internal static byte[] EncodePositions(IEnumerable<SyncChange> changes, CancellationToken cancellationToken)
    {
        var maxima = new Dictionary<Guid, long>();
        foreach (var change in changes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ref var last = ref System.Runtime.InteropServices.CollectionsMarshal.GetValueRefOrAddDefault(maxima, change.Replica, out _);
            last = Math.Max(last, change.Sequence);
            if (maxima.Count > MaximumBytes / """{"replica":"00000000000000000000000000000000","last":1}"""u8.Length)
            {
                throw TooLarge();
            }
        }

        return EncodeRows(maxima, static (writer, origin) => WritePosition(writer, origin.Key, origin.Value));
    }

    /// <summary>Decodes the largest held sequence of a remote replica.</summary>
    /// <param name="row">Observed row.</param>
    /// <returns>Replica and sequence.</returns>
    /// <exception cref="InvalidDataException">The row has another shape.</exception>
    internal static (Guid Replica, long Last) DecodePosition(ImmutableDictionary<string, object?> row) =>
        row.GetValueOrDefault(ReplicaColumn) is string text && Guid.TryParseExact(text, "N", out var replica) && row.GetValueOrDefault(LastColumn) is long last
            ? (replica, last)
            : throw new InvalidDataException("A sync position is not valid.");

    /// <summary>Decodes a page and checks that it answers the request.</summary>
    /// <param name="payload">JSON array of changes.</param>
    /// <param name="replica">Requested origin.</param>
    /// <param name="position">Requested exclusive sequence.</param>
    /// <returns>Between one and 1,024 changes in ascending sequence.</returns>
    /// <exception cref="InvalidDataException">The page is empty, too large, of another replica or not in order.</exception>
    internal static SyncChange[] Decode(byte[] payload, Guid replica, long position)
    {
        var page = JsonSerializer.Deserialize(payload, SyncJson.Default.SyncChangeArray);
        if (page is not { Length: > 0 and <= MaximumChanges })
        {
            throw Unexpected();
        }

        foreach (var change in page)
        {
            if (change?.Replica != replica || change.Sequence <= position)
            {
                throw Unexpected();
            }

            position = change.Sequence;
        }

        return page;
    }

    /// <summary>Writes one position.</summary>
    /// <param name="writer">Response writer.</param>
    /// <param name="replica">Origin.</param>
    /// <param name="last">Largest held sequence.</param>
    private static void WritePosition(Utf8JsonWriter writer, Guid replica, long last)
    {
        writer.WriteStartObject();
        writer.WriteString(ReplicaColumn, replica.ToString("N"));
        writer.WriteNumber(LastColumn, last);
        writer.WriteEndObject();
    }

    /// <summary>Encodes rows as the response of a named query.</summary>
    /// <typeparam name="T">Source of a row.</typeparam>
    /// <param name="items">Rows.</param>
    /// <param name="write">Writes the columns of a row.</param>
    /// <param name="partial">Whether to return a nonempty prefix on overflow.</param>
    /// <returns>JSON array of rows.</returns>
    /// <exception cref="InvalidDataException">The rows exceed one response.</exception>
    private static byte[] EncodeRows<T>(IEnumerable<T> items, Action<Utf8JsonWriter, T> write, bool partial = false)
    {
        var output = new ResponseBuffer();
        output.Write("["u8);
        var complete = output.Bytes.WrittenCount;
        try
        {
            using var writer = new Utf8JsonWriter(output);
            foreach (var item in items)
            {
                if (complete > 1)
                {
                    output.Write(","u8);
                }

                writer.Reset(output);
                write(writer, item);
                writer.Flush();
                complete = output.Bytes.WrittenCount;
            }
        }
        catch (InvalidDataException) when (partial && complete > 1)
        {
            // Discard the unfinished change and its comma.
        }

        var result = new byte[complete + 1];
        output.Bytes.WrittenSpan[..complete].CopyTo(result);
        result[complete] = (byte)']';
        return result;
    }

    /// <summary>Creates the failure for a response above the limits of V1.</summary>
    /// <returns>The failure to throw.</returns>
    private static InvalidDataException TooLarge() => new("The sync response exceeds the link limits.");

    /// <summary>Creates the failure for a page that does not answer its request.</summary>
    /// <returns>The failure to throw.</returns>
    private static InvalidDataException Unexpected() => new("A sync page does not match its request.");

    /// <summary>Reserves the closing bracket and checks actual bytes, including separators.</summary>
    private sealed class ResponseBuffer : IBufferWriter<byte>
    {
        /// <summary>Gets the committed bytes.</summary>
        internal ArrayBufferWriter<byte> Bytes { get; } = new();

        /// <inheritdoc/>
        public void Advance(int count)
        {
            if (count >= MaximumBytes - Bytes.WrittenCount)
            {
                throw TooLarge();
            }

            Bytes.Advance(count);
        }

        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public Memory<byte> GetMemory(int sizeHint = 0) => Bytes.GetMemory(sizeHint);

        /// <inheritdoc/>
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
        public Span<byte> GetSpan(int sizeHint = 0) => GetMemory(sizeHint).Span;
    }
}
