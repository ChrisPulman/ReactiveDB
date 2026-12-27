// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Security.Cryptography;

namespace ReactiveDB;

/// <summary>Writes and reads the encrypted pages that follow a file head.</summary>
internal static class ProtectedContent
{
    /// <summary>Bytes written or read in one file operation.</summary>
    internal const int BatchSize = 16 * CheckpointPageFile.PageSize;

    /// <summary>Encrypts a complete plaintext image to a new file or stream.</summary>
    /// <param name="stream">Empty destination.</param>
    /// <param name="head">Head created for this file only.</param>
    /// <param name="cipher">Cipher derived from the head.</param>
    /// <param name="parts">Consecutive parts of the plaintext.</param>
    /// <param name="write">Optional write seam for recovery drills.</param>
    /// <param name="token">Cancels output.</param>
    /// <returns>Completion of flushed output.</returns>
    internal static async ValueTask WriteAsync(
        Stream stream,
        ProtectedHead head,
        ProtectedCipher cipher,
        ReadOnlyMemory<byte>[] parts,
        Func<Stream, ReadOnlyMemory<byte>, CancellationToken, ValueTask>? write,
        CancellationToken token)
    {
        var source = new PartReader(parts);
        var remaining = head.PaddedLength;
        var batch = new byte[Math.Min(head.FileLength, Math.Max(BatchSize, head.Bytes.Length + CheckpointPageFile.PageSize))];
        var page = new byte[Math.Min(remaining, ProtectedCipher.PageCapacity)];
        head.Bytes.CopyTo(batch, 0);
        var filled = head.Bytes.Length;
        try
        {
            while (remaining > 0)
            {
                var length = (int)Math.Min(remaining, page.Length);
                if (filled + length + ProtectedCipher.Overhead > batch.Length)
                {
                    await WriteBlockAsync(stream, batch.AsMemory(0, filled), write, token).ConfigureAwait(false);
                    filled = 0;
                }

                source.Fill(page.AsSpan(0, length));
                filled += cipher.Encrypt(page.AsSpan(0, length), batch.AsSpan(filled));
                remaining -= length;
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(page);
        }

        await WriteBlockAsync(stream, batch.AsMemory(0, filled), write, token).ConfigureAwait(false);
        await stream.FlushAsync(token).ConfigureAwait(false);
    }

    /// <summary>Authenticates and decrypts all pages before returning any plaintext.</summary>
    /// <param name="stream">Source positioned after the head.</param>
    /// <param name="head">Validated head.</param>
    /// <param name="cipher">Cipher derived from the head.</param>
    /// <param name="token">Cancels input.</param>
    /// <returns>The plaintext image without padding.</returns>
    /// <exception cref="InvalidDataException">The length is wrong or a page does not authenticate.</exception>
    internal static async ValueTask<ArraySegment<byte>> ReadAsync(Stream stream, ProtectedHead head, ProtectedCipher cipher, CancellationToken token)
    {
        if (stream.Length != head.FileLength)
        {
            throw new InvalidDataException("Truncated or extended encrypted ReactiveDB file.");
        }

        var image = new byte[head.PaddedLength];
        var stored = head.FileLength - head.Bytes.Length;
        var batch = new byte[Math.Min(stored, BatchSize)];
        var offset = 0;
        var number = 0L;
        try
        {
            while (stored > 0)
            {
                var count = (int)Math.Min(stored, batch.Length);
                await stream.ReadExactlyAsync(batch.AsMemory(0, count), token).ConfigureAwait(false);
                stored -= count;
                for (var start = 0; start < count; start += CheckpointPageFile.PageSize)
                {
                    var page = batch.AsSpan(start, Math.Min(CheckpointPageFile.PageSize, count - start));
                    var length = page.Length - ProtectedCipher.Overhead;
                    cipher.Decrypt(number, page, image.AsSpan(offset, length));
                    offset += length;
                    number++;
                }
            }
        }
        catch
        {
            CryptographicOperations.ZeroMemory(image);
            throw;
        }

        return new(image, 0, (int)head.Length);
    }

    /// <summary>Copies the encrypted pages of a file behind a new head without decrypting them.</summary>
    /// <param name="source">Current file, positioned after its head.</param>
    /// <param name="destination">Empty destination.</param>
    /// <param name="head">Head with a new envelope for the same content.</param>
    /// <param name="write">Optional write seam for recovery drills.</param>
    /// <param name="token">Cancels output.</param>
    /// <returns>Completion of flushed output.</returns>
    internal static async ValueTask CopyAsync(
        Stream source,
        Stream destination,
        ProtectedHead head,
        Func<Stream, ReadOnlyMemory<byte>, CancellationToken, ValueTask>? write,
        CancellationToken token)
    {
        await WriteBlockAsync(destination, head.Bytes, write, token).ConfigureAwait(false);
        var batch = new byte[BatchSize];
        int count;
        while ((count = await source.ReadAsync(batch, token).ConfigureAwait(false)) != 0)
        {
            await WriteBlockAsync(destination, batch.AsMemory(0, count), write, token).ConfigureAwait(false);
        }

        await destination.FlushAsync(token).ConfigureAwait(false);
    }

    /// <summary>Writes one batch directly or through the seam.</summary>
    /// <param name="stream">Destination.</param>
    /// <param name="block">Encrypted bytes.</param>
    /// <param name="write">Optional write seam.</param>
    /// <param name="token">Cancels output.</param>
    /// <returns>Completion of the write.</returns>
    private static ValueTask WriteBlockAsync(Stream stream, ReadOnlyMemory<byte> block, Func<Stream, ReadOnlyMemory<byte>, CancellationToken, ValueTask>? write, CancellationToken token) =>
        write is null ? stream.WriteAsync(block, token) : write(stream, block, token);

    /// <summary>Reads consecutive memory parts and pads the end with zeros.</summary>
    /// <param name="parts">Plaintext parts.</param>
    private sealed class PartReader(ReadOnlyMemory<byte>[] parts)
    {
        /// <summary>Current part.</summary>
        private int _part;

        /// <summary>Position in the current part.</summary>
        private int _offset;

        /// <summary>Fills a page completely.</summary>
        /// <param name="page">Destination.</param>
        internal void Fill(Span<byte> page)
        {
            while (_part < parts.Length && !page.IsEmpty)
            {
                var available = parts[_part].Span[_offset..];
                var count = Math.Min(available.Length, page.Length);
                available[..count].CopyTo(page);
                page = page[count..];
                _offset += count;
                if (_offset < parts[_part].Length)
                {
                    continue;
                }

                _part++;
                _offset = 0;
            }

            page.Clear();
        }
    }
}
