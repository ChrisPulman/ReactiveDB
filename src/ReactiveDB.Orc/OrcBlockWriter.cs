// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.IO.Compression;

namespace ReactiveDB;

/// <summary>Writes independent three-byte-framed ORC blocks with one reusable scratch buffer per export.</summary>
internal sealed class OrcBlockWriter : IDisposable
{
    /// <summary>Little-endian frame header width.</summary>
    private const int Header = 3;

    /// <summary>Physical byte limit including block headers.</summary>
    private readonly OrcWriteBudget _physical = new();

    /// <summary>Immutable encoding settings.</summary>
    private readonly OrcWriteOptions _options;

    /// <summary>Temporary encoded payload with space reserved for the header.</summary>
    private readonly MemoryStream _scratch = new();

    /// <summary>Optional reusable compression context.</summary>
    private readonly ZstdSharp.Compressor? _compressor;

    /// <summary>Initializes a new instance of the <see cref="OrcBlockWriter"/> class.</summary>
    /// <param name="options">Validated settings.</param>
    internal OrcBlockWriter(OrcWriteOptions options)
    {
        _options = options;
        if (options.Compression == OrcCompression.Zstandard)
        {
            _compressor = new();
        }
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _compressor?.Dispose();
        _scratch.Dispose();
    }

    /// <summary>Begins a new stripe or file footer.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Reset() => _physical.Reset();

    /// <summary>Emits one logical stream and reports its physical length.</summary>
    /// <param name="destination">Open output.</param>
    /// <param name="data">Unencoded bytes.</param>
    /// <param name="token">Output cancellation.</param>
    /// <returns>Bytes written, including framing.</returns>
    internal async ValueTask<int> WriteAsync(Stream destination, ReadOnlyMemory<byte> data, CancellationToken token)
    {
        if (_options.Compression == OrcCompression.None)
        {
            await destination.WriteAsync(data, token).ConfigureAwait(false);
            return data.Length;
        }

        var total = 0;
        while (!data.IsEmpty)
        {
            token.ThrowIfCancellationRequested();
            var size = Math.Min(data.Length, _options.BlockSize);
            var frame = Frame(data.Span[..size], token);
            _physical.Consume(frame.Length);
            await destination.WriteAsync(frame, token).ConfigureAwait(false);
            total += frame.Length;
            data = data[size..];
        }

        return total;
    }

    /// <summary>Stores original bytes when compression would not reduce the payload.</summary>
    /// <param name="data">One nonempty chunk.</param>
    /// <param name="token">Compression cancellation.</param>
    /// <returns>Borrowed buffer valid until the next call.</returns>
    private ReadOnlyMemory<byte> Frame(ReadOnlySpan<byte> data, CancellationToken token)
    {
        const int secondShift = 8;
        const int thirdShift = 16;
        const int lastByte = 2;
        var size = Encode(data, token);
        var buffer = _scratch.GetBuffer();
        var original = size >= data.Length;
        if (original)
        {
            data.CopyTo(buffer.AsSpan(Header));
            size = data.Length;
        }

        var flags = (size << 1) | (original ? 1 : 0);
        buffer[0] = (byte)flags;
        buffer[1] = (byte)(flags >> secondShift);
        buffer[lastByte] = (byte)(flags >> thirdShift);
        return buffer.AsMemory(0, Header + size);
    }

    /// <summary>Encodes an independent chunk after the reserved header.</summary>
    /// <param name="data">Block bytes.</param>
    /// <param name="token">Compression cancellation.</param>
    /// <returns>Encoded payload length.</returns>
    private int Encode(ReadOnlySpan<byte> data, CancellationToken token)
    {
        if (_compressor is not null)
        {
            var capacity = Header + ZstdSharp.Compressor.GetCompressBound(data.Length);
            if (_scratch.Capacity < capacity)
            {
                _scratch.Capacity = capacity;
            }

            return _compressor.Wrap(data, _scratch.GetBuffer().AsSpan(Header));
        }

        _scratch.SetLength(Header);
        _scratch.Position = Header;
        if (_options.Compression == OrcCompression.Snappy)
        {
            RawSnappyEncoder.Compress(data, _scratch, token);
        }
        else if (_options.Compression == OrcCompression.Lzo)
        {
            OrcLzoEncoder.Compress(data, _scratch);
        }
        else if (_options.Compression == OrcCompression.Lz4)
        {
            RawLz4Encoder.Compress(data, _scratch);
        }
        else
        {
            using var encoder = new DeflateStream(_scratch, CompressionLevel.Fastest, leaveOpen: true);
            encoder.Write(data);
        }

        return (int)_scratch.Length - Header;
    }
}
