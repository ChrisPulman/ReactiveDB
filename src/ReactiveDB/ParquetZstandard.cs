// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Bounded managed Zstandard page decoding.</summary>
internal static class ParquetZstandard
{
    /// <summary>Compresses a bounded page into a Zstandard frame.</summary>
    /// <param name="data">Uncompressed page bytes.</param>
    /// <returns>Compressed frame.</returns>
    internal static byte[] Compress(byte[] data)
    {
        ArgumentNullException.ThrowIfNull(data);
        const int maximumPageBytes = 67_108_864;
        ArgumentOutOfRangeException.ThrowIfGreaterThan(data.Length, maximumPageBytes);
        using var compressor = new Encoder();
        return compressor.Compress(data);
    }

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

    /// <summary>Owns reusable bounded compression resources for one export.</summary>
    internal sealed class Encoder : IDisposable
    {
        /// <summary>Private compressor state.</summary>
        private readonly ZstdSharp.Compressor _compressor = new();

        /// <summary>Current pooled output buffer.</summary>
        private byte[]? _scratch;

        /// <summary>Clears and releases compression resources.</summary>
        public void Dispose()
        {
            _compressor.Dispose();
            if (_scratch is null)
            {
                return;
            }

            System.Buffers.ArrayPool<byte>.Shared.Return(_scratch, clearArray: true);
            _scratch = null;
        }

        /// <summary>Compresses an independent page.</summary>
        /// <param name="data">Plain page bytes.</param>
        /// <returns>Exact frame bytes.</returns>
        internal byte[] Compress(byte[] data)
        {
            ArgumentNullException.ThrowIfNull(data);
            const int maximumPageBytes = 67_108_864;
            ArgumentOutOfRangeException.ThrowIfGreaterThan(data.Length, maximumPageBytes);
            var bound = ZstdSharp.Compressor.GetCompressBound(data.Length);
            if (_scratch is null || _scratch.Length < bound)
            {
                var next = System.Buffers.ArrayPool<byte>.Shared.Rent(bound);
                if (_scratch is not null)
                {
                    System.Buffers.ArrayPool<byte>.Shared.Return(_scratch, clearArray: true);
                }

                _scratch = next;
            }

            var written = _compressor.Wrap(data, _scratch);
            return _scratch.AsSpan(0, written).ToArray();
        }
    }
}
