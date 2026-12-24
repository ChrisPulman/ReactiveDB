// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using System.Text;

namespace ReactiveDB;

/// <summary>Reads bounded UTF-8 lines from a Delta history stream.</summary>
internal static class DeltaHistoryLines
{
    /// <summary>Initial rented input capacity.</summary>
    private const int InitialCapacity = 16_384;

    /// <summary>Reads nonblank lines using memory borrowed until the next move.</summary>
    /// <param name="stream">Caller-owned readable stream.</param>
    /// <param name="maximumLineBytes">Positive maximum raw line length excluding LF.</param>
    /// <param name="cancellationToken">Cancels reading and enumeration.</param>
    /// <returns>Line bytes without an initial UTF-8 BOM or trailing CR.</returns>
    /// <exception cref="InvalidDataException">A raw line exceeds the byte limit.</exception>
    internal static async IAsyncEnumerable<ReadOnlyMemory<byte>> ReadAsync(
        Stream stream,
        int maximumLineBytes,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var capacity = (int)Math.Min((long)maximumLineBytes + 1, InitialCapacity);
        var buffer = ArrayPool<byte>.Shared.Rent(capacity);
        var start = 0;
        var scanned = 0;
        var end = 0;
        var first = true;
        var complete = false;
        try
        {
            while (true)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (TryLine(buffer, ref start, scanned, end, complete, maximumLineBytes, out var line))
                {
                    scanned = 0;
                    if (first)
                    {
                        first = false;
                        line = StripBom(line);
                    }

                    if (!Blank(line.Span))
                    {
                        yield return line;
                    }

                    continue;
                }

                if (complete)
                {
                    yield break;
                }

                if (end - start > maximumLineBytes)
                {
                    throw new InvalidDataException("Delta history line exceeds the byte limit.");
                }

                Prepare(ref buffer, ref start, ref end, maximumLineBytes);
                scanned = end;
                var count = await stream.ReadAsync(buffer.AsMemory(end), cancellationToken).ConfigureAwait(false);
                complete = count == 0;
                end += count;
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>Moves an incomplete line to the front and makes space for the next read.</summary>
    /// <param name="buffer">Current pooled storage.</param>
    /// <param name="start">First retained byte.</param>
    /// <param name="end">End of populated bytes.</param>
    /// <param name="maximumLineBytes">Physical limit.</param>
    private static void Prepare(ref byte[] buffer, ref int start, ref int end, int maximumLineBytes)
    {
        if (start != 0)
        {
            buffer.AsSpan(start, end - start).CopyTo(buffer);
            end -= start;
            start = 0;
        }

        if (end == buffer.Length)
        {
            buffer = Grow(buffer, end, maximumLineBytes);
        }
    }

    /// <summary>Consumes a complete line and enforces its raw length before trimming.</summary>
    /// <param name="buffer">Input storage.</param>
    /// <param name="start">First unread byte, advanced on success.</param>
    /// <param name="scanned">Bytes already checked in the current line.</param>
    /// <param name="end">Offset after the buffered bytes.</param>
    /// <param name="complete">Whether the stream has ended.</param>
    /// <param name="maximumLineBytes">Maximum raw line length.</param>
    /// <param name="line">Borrowed line without a trailing CR.</param>
    /// <returns>Whether a complete line was available.</returns>
    /// <exception cref="InvalidDataException">The raw line exceeds the byte limit.</exception>
    private static bool TryLine(byte[] buffer, ref int start, int scanned, int end, bool complete, int maximumLineBytes, out ReadOnlyMemory<byte> line)
    {
        line = default;
        var newline = Array.IndexOf(buffer, (byte)'\n', start + scanned, end - start - scanned);
        if (newline < 0 && (!complete || start == end))
        {
            return false;
        }

        var lineEnd = newline < 0 ? end : newline;
        var length = lineEnd - start;
        if (length > maximumLineBytes)
        {
            throw new InvalidDataException("Delta history line exceeds the byte limit.");
        }

        var trimmed = newline >= 0 && length > 0 && buffer[lineEnd - 1] == '\r' ? length - 1 : length;
        line = buffer.AsMemory(start, trimmed);
        start = newline < 0 ? end : newline + 1;
        return true;
    }

    /// <summary>Strips a UTF-8 BOM from the start of the stream only.</summary>
    /// <param name="line">First physical line.</param>
    /// <returns>The line with its BOM removed if present.</returns>
    private static ReadOnlyMemory<byte> StripBom(ReadOnlyMemory<byte> line) =>
        line.Span.StartsWith("\uFEFF"u8) ? line["\uFEFF"u8.Length..] : line;

    /// <summary>Checks Unicode whitespace without allocating decoded text.</summary>
    /// <param name="line">UTF-8 line bytes.</param>
    /// <returns>Whether the line is empty or consists only of whitespace.</returns>
    private static bool Blank(ReadOnlySpan<byte> line)
    {
        while (!line.IsEmpty)
        {
            if (Rune.DecodeFromUtf8(line, out var character, out var consumed) != OperationStatus.Done || !Rune.IsWhiteSpace(character))
            {
                return false;
            }

            line = line[consumed..];
        }

        return true;
    }

    /// <summary>Expands a full buffer to accommodate a longer physical line.</summary>
    /// <param name="buffer">Previous storage.</param>
    /// <param name="count">Bytes retained in the buffer.</param>
    /// <param name="maximumLineBytes">Maximum raw line length.</param>
    /// <returns>Replacement pooled storage containing the retained bytes.</returns>
    private static byte[] Grow(byte[] buffer, int count, int maximumLineBytes)
    {
        const int growth = 2;
        var requested = (int)Math.Min(int.MaxValue, Math.Min((long)buffer.Length * growth, (long)maximumLineBytes + 1));
        var expanded = ArrayPool<byte>.Shared.Rent(requested);
        buffer.AsSpan(0, count).CopyTo(expanded);
        ArrayPool<byte>.Shared.Return(buffer);
        return expanded;
    }
}
