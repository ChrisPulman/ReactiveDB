// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

namespace ReactiveDB;

/// <summary>Reads Apache ORC streams.</summary>
public static partial class OrcFile
{
    /// <summary>Expands the framed raw DEFLATE blocks in an ORC stream.</summary>
    /// <param name="input">The compressed stream including block headers.</param>
    /// <param name="blockSize">The maximum expanded size of a block.</param>
    /// <param name="remaining">Available bytes for this stream.</param>
    /// <param name="token">The cancellation token.</param>
    /// <returns>The expanded stream.</returns>
    /// <exception cref="FormatException">The compression framing or contents are invalid.</exception>
    private static byte[] InflateOrc(ReadOnlySpan<byte> input, int blockSize, int remaining, CancellationToken token)
    {
        const int headerBytes = 3;
        const int byteBits = 8;
        const int lastHeaderByte = 2;
        const int originalMask = 1;
        const int lengthShift = 1;
        const int bufferBytes = 8192;
        using var output = new MemoryStream();
        var buffer = new byte[Math.Min(bufferBytes, blockSize)];
        var offset = 0;
        while (offset < input.Length)
        {
            token.ThrowIfCancellationRequested();
            if (input.Length - offset < headerBytes)
            {
                throw new FormatException("Truncated ORC compression header.");
            }

            var header = input[offset] | (input[offset + 1] << byteBits) | (input[offset + lastHeaderByte] << (byteBits * lastHeaderByte));
            offset += headerBytes;
            var length = header >> lengthShift;
            if (length == 0 || length > input.Length - offset)
            {
                throw new FormatException("Invalid ORC compression block length.");
            }

            var block = input.Slice(offset, length);
            offset += length;
            if ((header & originalMask) != 0)
            {
                if (length > Math.Min(blockSize, remaining - output.Length))
                {
                    throw new FormatException("ORC compression limit exceeded.");
                }

                output.Write(block);
                continue;
            }

            InflateOrcBlock(block, blockSize, output, buffer, remaining, token);
        }

        return output.ToArray();
    }

    /// <summary>Expands a bounded raw DEFLATE block.</summary>
    /// <param name="block">Encoded bytes.</param>
    /// <param name="blockSize">Block output limit.</param>
    /// <param name="output">Accumulated output.</param>
    /// <param name="buffer">Copy buffer.</param>
    /// <param name="remaining">Available bytes for this stream.</param>
    /// <param name="token">Cancellation token.</param>
    /// <exception cref="FormatException">Invalid block.</exception>
    private static void InflateOrcBlock(ReadOnlySpan<byte> block, int blockSize, MemoryStream output, byte[] buffer, int remaining, CancellationToken token)
    {
        using var source = new DeflateInput(block.ToArray());
        using var inflater = new DeflateStream(source, CompressionMode.Decompress);
        var expanded = 0;
        try
        {
            int read;
            while ((read = inflater.Read(buffer)) != 0)
            {
                token.ThrowIfCancellationRequested();
                if (read > Math.Min(blockSize - expanded, remaining - output.Length))
                {
                    throw new FormatException("ORC compression limit exceeded.");
                }

                expanded += read;
                output.Write(buffer, 0, read);
            }
        }
        catch (InvalidDataException exception)
        {
            throw new FormatException("Invalid ORC DEFLATE block.", exception);
        }
    }

    /// <summary>Detects reads past a compressed chunk before the final DEFLATE block.</summary>
    /// <param name="bytes">Raw compressed bytes.</param>
    private sealed class DeflateInput(byte[] bytes) : MemoryStream(bytes, false)
    {
        /// <inheritdoc/>
        public override int Read(byte[] buffer, int offset, int count)
        {
            var read = base.Read(buffer, offset, count);
            return read > 0 ? read : throw new FormatException("Truncated ORC DEFLATE block.");
        }
    }
}
