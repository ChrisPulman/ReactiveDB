// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Bounded managed Zstandard page decoding.</summary>
internal static class ParquetZstandard
{
    /// <summary>Decodes into an explicitly bounded page buffer.</summary>
    /// <param name="compressed">Compressed page.</param>
    /// <param name="expectedLength">Exact output length.</param>
    /// <returns>Decoded bytes.</returns>
    /// <exception cref="InvalidDataException">Invalid compressed page.</exception>
    internal static byte[] Decompress(byte[] compressed, int expectedLength)
    {
        ArgumentNullException.ThrowIfNull(compressed);
        ArgumentOutOfRangeException.ThrowIfNegative(expectedLength);
        const int maximumPageBytes = 67_108_864;
        ArgumentOutOfRangeException.ThrowIfGreaterThan(expectedLength, maximumPageBytes);
        try
        {
            using var decoder = new ZstdSharp.Decompressor();
            var output = new byte[expectedLength];
            var written = decoder.Unwrap(compressed, output);
            if (written != expectedLength)
            {
                throw new InvalidDataException("Zstandard page length mismatch.");
            }

            return output;
        }
        catch (ZstdSharp.ZstdException exception)
        {
            throw new InvalidDataException("Invalid Zstandard page.", exception);
        }
    }
}
