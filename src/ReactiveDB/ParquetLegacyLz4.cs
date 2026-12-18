// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Bounded legacy LZ4 page framing.</summary>
internal static class ParquetLegacyLz4
{
    /// <summary>Legacy LZ4 wire codec identifier.</summary>
    internal const int Codec = 5;

    /// <summary>Length prefix width.</summary>
    private const int PrefixWidth = sizeof(int);

    /// <summary>Decodes framed pages, with compatibility for legacy raw pages.</summary>
    /// <param name="compressed">Page bytes.</param>
    /// <param name="expectedLength">Exact output length.</param>
    /// <returns>Decoded page.</returns>
    internal static byte[] Decompress(byte[] compressed, int expectedLength)
    {
        ArgumentNullException.ThrowIfNull(compressed);
        ArgumentOutOfRangeException.ThrowIfNegative(expectedLength);
        var output = new byte[expectedLength];
        try
        {
            DecodeFramed(compressed, output);
        }
        catch (FormatException)
        {
            _ = ParquetLz4.DecompressBounded(compressed, output, true);
        }

        return output;
    }

    /// <summary>Decodes length prefixed blocks and chunks.</summary>
    /// <param name="compressed">Page bytes.</param>
    /// <param name="output">Output destination.</param>
    /// <exception cref="FormatException">Invalid framing.</exception>
    private static void DecodeFramed(byte[] compressed, Span<byte> output)
    {
        var expectedLength = output.Length;
        var input = 0;
        var written = 0;
        while (input < compressed.Length)
        {
            var blockLength = ReadLength(compressed, ref input);
            if (blockLength <= 0 || blockLength > expectedLength - written)
            {
                throw new FormatException("Invalid LZ4 block length.");
            }

            var blockEnd = written + blockLength;
            while (written < blockEnd)
            {
                var chunkLength = ReadLength(compressed, ref input);
                if (chunkLength <= 0 || chunkLength > compressed.Length - input)
                {
                    throw new FormatException("Invalid LZ4 chunk length.");
                }

                var chunk = ParquetLz4.DecompressBounded(compressed.AsSpan(input, chunkLength), output.Slice(written, blockEnd - written), false);
                if (chunk == 0)
                {
                    throw new FormatException("Empty LZ4 chunk.");
                }

                written += chunk;
                input += chunkLength;
            }
        }

        if (written != expectedLength)
        {
            throw new FormatException("LZ4 page length mismatch.");
        }
    }

    /// <summary>Reads a big endian length prefix.</summary>
    /// <param name="data">Input bytes.</param>
    /// <param name="position">Current offset.</param>
    /// <returns>Length.</returns>
    /// <exception cref="FormatException">Truncated prefix.</exception>
    private static int ReadLength(byte[] data, ref int position)
    {
        if (data.Length - position < PrefixWidth)
        {
            throw new FormatException("Truncated LZ4 length prefix.");
        }

        var length = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(data.AsSpan(position, PrefixWidth));
        position += PrefixWidth;
        return length;
    }
}
