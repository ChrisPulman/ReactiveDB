// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB;

/// <summary>Owns a query-local, bounded, checksummed temporary block stream.</summary>
internal sealed class SqlSpillFile : IDisposable
{
    /// <summary>Encoded file header size.</summary>
    private const int HeaderLength = 24;

    /// <summary>Encoded block header size.</summary>
    private const int BlockHeaderLength = 8;

    /// <summary>File format signature.</summary>
    private const uint Magic = 0x53584252;

    /// <summary>Supported encoding version.</summary>
    private const int Version = 1;

    /// <summary>Owning query resource account.</summary>
    private readonly SqlQueryResources _resources;

    /// <summary>Maximum decoded block length.</summary>
    private readonly int _maxBlockBytes;

    /// <summary>Unique temporary file ownership identity.</summary>
    private readonly Guid _owner = Guid.NewGuid();

    /// <summary>Encoded block header size of this file, including any authentication tag.</summary>
    private readonly int _blockHeader = BlockHeaderLength;

    /// <summary>Cipher with a random key that only this file uses, or null for plaintext blocks.</summary>
    private readonly SqlSpillCipher? _cipher;

    /// <summary>Exclusive temporary file handle.</summary>
    private readonly FileStream _stream;

    /// <summary>Disk space reserved for this file.</summary>
    private long _reservedBytes;

    /// <summary>Whether block reading has begun.</summary>
    private bool _reading;

    /// <summary>Initializes a new instance of the <see cref="SqlSpillFile"/> class.</summary>
    /// <param name="resources">Owning query resource account.</param>
    /// <param name="maxBlockBytes">Maximum encoded payload size.</param>
    internal SqlSpillFile(SqlQueryResources resources, int maxBlockBytes)
    {
        ArgumentNullException.ThrowIfNull(resources);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxBlockBytes);
        _resources = resources;
        _maxBlockBytes = maxBlockBytes;
        Path = System.IO.Path.Combine(resources.SpillDirectory, $"spill-{_owner:N}.tmp");
        Reserve(HeaderLength);
        try
        {
            _stream = resources.OpenSpillFile(Path);
            Span<byte> header = stackalloc byte[HeaderLength];
            BinaryPrimitives.WriteUInt32LittleEndian(header, Magic);
            BinaryPrimitives.WriteInt32LittleEndian(header[sizeof(int)..], Version);
            _ = _owner.TryWriteBytes(header[BlockHeaderLength..]);
            _stream.Write(header);
            resources.RecordSpillWrite(HeaderLength);
            if (resources.ProtectSpill)
            {
                _cipher = new(_owner);
                _blockHeader = SqlSpillCipher.HeaderLength;
            }
        }
        catch
        {
            resources.CloseSpillFile(Path, 0);
            resources.ReleaseSpill(HeaderLength);
            throw;
        }
    }

    /// <summary>Gets the owned path, for diagnostics.</summary>
    internal string Path { get; }

    /// <summary>Gets the offset at which the next block starts.</summary>
    internal long Length => _reservedBytes;

    /// <summary>Closes the handle, removes the file and returns its quota exactly once.</summary>
    public void Dispose()
    {
        _cipher?.Dispose();
        _stream.Dispose();
        _resources.CloseSpillFile(Path, _reservedBytes);
    }

    /// <summary>Appends one block after validating its bound and reserving disk quota.</summary>
    /// <param name="bytes">Block payload.</param>
    /// <param name="token">Query cancellation.</param>
    /// <exception cref="InvalidOperationException">The stream is already reading, the payload exceeds the bound or disk quota is exhausted.</exception>
    internal void WriteBlock(ReadOnlySpan<byte> bytes, CancellationToken token = default)
    {
        ObjectDisposedException.ThrowIf(!_stream.CanRead, this);
        token.ThrowIfCancellationRequested();
        if (_reading)
        {
            throw new InvalidOperationException("Cannot append to a spill file after reading has begun.");
        }

        if (bytes.Length > _maxBlockBytes)
        {
            throw new InvalidOperationException("Sort spill block exceeds its encoding limit.");
        }

        var frameBytes = checked(_blockHeader + bytes.Length);
        if (_cipher is null)
        {
            Span<byte> header = stackalloc byte[BlockHeaderLength];
            BinaryPrimitives.WriteInt32LittleEndian(header, bytes.Length);
            BinaryPrimitives.WriteUInt32LittleEndian(header[sizeof(int)..], RawCrc32.Checksum(bytes, token));
            Reserve(frameBytes);
            _stream.Write(header);
            _stream.Write(bytes);
        }
        else
        {
            var offset = _reservedBytes;
            Reserve(frameBytes);
            _cipher.Write(_stream, offset, bytes);
        }

        _resources.RecordSpillWrite(frameBytes);
        token.ThrowIfCancellationRequested();
    }

    /// <summary>Validates ownership and format before reading blocks from the beginning.</summary>
    /// <exception cref="InvalidDataException">The file length or ownership header is invalid.</exception>
    internal void Rewind()
    {
        ObjectDisposedException.ThrowIf(!_stream.CanRead, this);
        _stream.Flush();
        if (_stream.Length != _reservedBytes)
        {
            throw new InvalidDataException("Sort spill file length is invalid.");
        }

        _stream.Position = 0;
        Span<byte> header = stackalloc byte[HeaderLength];
        ReadExactly(header);
        if (BinaryPrimitives.ReadUInt32LittleEndian(header) != Magic
            || BinaryPrimitives.ReadInt32LittleEndian(header[sizeof(int)..]) != Version
            || new Guid(header[BlockHeaderLength..]) != _owner)
        {
            throw new InvalidDataException("Sort spill header, version or query ownership is invalid.");
        }

        _reading = true;
    }

    /// <summary>Returns to the append position after an independent read pass.</summary>
    internal void ResumeWriting()
    {
        _stream.Position = _reservedBytes;
        _reading = false;
    }

    /// <summary>Reads with an independent cursor for interleaved replay passes.</summary>
    /// <param name="position">Next frame offset; zero starts a validated pass.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Next validated payload, or null at the end.</returns>
    internal byte[]? ReadBlockAt(ref long position, CancellationToken token)
    {
        if (position == 0)
        {
            Rewind();
            position = HeaderLength;
        }

        _stream.Position = position;
        _reading = true;
        var block = ReadBlock(token);
        position = _stream.Position;
        return block;
    }

    /// <summary>Reads a validated bounded block, or null at the exact end of the stream.</summary>
    /// <param name="token">Query cancellation.</param>
    /// <returns>The next payload or null at the exact file boundary.</returns>
    /// <exception cref="InvalidDataException">The length, checksum or file header is invalid.</exception>
    internal byte[]? ReadBlock(CancellationToken token = default)
    {
        ObjectDisposedException.ThrowIf(!_stream.CanRead, this);
        token.ThrowIfCancellationRequested();
        if (!_reading)
        {
            Rewind();
        }

        if (_stream.Position == _reservedBytes)
        {
            return null;
        }

        var offset = _stream.Position;
        Span<byte> header = stackalloc byte[SqlSpillCipher.HeaderLength];
        header = header[.._blockHeader];
        ReadExactly(header);
        var length = BinaryPrimitives.ReadInt32LittleEndian(header);
        if (length < 0 || length > _maxBlockBytes || length > _reservedBytes - _stream.Position)
        {
            throw new InvalidDataException("Sort spill block length is invalid.");
        }

        var bytes = new byte[length];
        ReadExactly(bytes);
        if (_cipher is not null)
        {
            _cipher.Decrypt(offset, header, bytes);
        }
        else if (RawCrc32.Checksum(bytes, token) != BinaryPrimitives.ReadUInt32LittleEndian(header[sizeof(int)..]))
        {
            throw new InvalidDataException("Sort spill block checksum is invalid.");
        }

        token.ThrowIfCancellationRequested();
        return bytes;
    }

    /// <summary>Reads a block in a stream whose blocks before the final block have a fixed payload size.</summary>
    /// <param name="index">Zero-based block position.</param>
    /// <param name="payloadBytes">Payload size of a full block.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Validated block contents.</returns>
    /// <exception cref="InvalidDataException">The block does not exist.</exception>
    internal byte[] ReadFixedBlock(int index, int payloadBytes, CancellationToken token)
    {
        if (!_reading)
        {
            Rewind();
        }

        _stream.Position = HeaderLength + ((long)index * (_blockHeader + payloadBytes));
        return ReadBlock(token) ?? throw new InvalidDataException("Join spill block is missing.");
    }

    /// <summary>Reserves storage before any write.</summary>
    /// <param name="bytes">Encoded byte count.</param>
    /// <exception cref="InvalidOperationException">The disk quota is exhausted.</exception>
    private void Reserve(long bytes)
    {
        if (!_resources.TryReserveSpill(bytes))
        {
            throw new InvalidOperationException("Sort exceeded query_spill_bytes before writing a spill block.");
        }

        _reservedBytes = checked(_reservedBytes + bytes);
    }

    /// <summary>Reads an entire bounded field.</summary>
    /// <param name="bytes">Destination field.</param>
    /// <exception cref="InvalidDataException">The file ends inside a field.</exception>
    private void ReadExactly(Span<byte> bytes)
    {
        try
        {
            _stream.ReadExactly(bytes);
        }
        catch (EndOfStreamException error)
        {
            throw new InvalidDataException("Sort spill data is truncated.", error);
        }
    }
}
