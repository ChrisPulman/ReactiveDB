// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Microsoft.Win32.SafeHandles;

namespace ReactiveDB.PowerLoss;

/// <summary>A virtual disk composed of a read-only base image, recorded log writes, and private writes.</summary>
/// <param name="image">Read-only base image.</param>
/// <param name="size">Disk size in bytes.</param>
/// <param name="log">Log holding recorded write data.</param>
/// <param name="recording">Whether guest writes are appended to the log rather than kept private.</param>
internal sealed class BlockOverlay(SafeFileHandle image, long size, WriteLog log, bool recording)
{
    /// <summary>Sector size advertised to the client.</summary>
    internal const int SectorSize = 512;

    /// <summary>Marks a discarded sector, which reads as zeros.</summary>
    private const long Discarded = -1;

    /// <summary>Sectors mapped to recorded log data.</summary>
    private readonly Dictionary<long, long> _recorded = [];

    /// <summary>Sectors written privately, such as journal replay during checking.</summary>
    private readonly Dictionary<long, byte[]> _private = [];

    /// <summary>Gets the disk size in bytes.</summary>
    internal long Size => size;

    /// <summary>Applies one recorded request to the overlay.</summary>
    /// <param name="entry">Recorded request.</param>
    internal void Apply(in LogEntry entry)
    {
        if (entry.Kind == LogKind.Flush)
        {
            return;
        }

        var first = entry.Offset / SectorSize;
        for (var index = 0L; index < entry.Length / SectorSize; index++)
        {
            _recorded[first + index] = entry.Kind == LogKind.Write ? entry.DataOffset + (index * SectorSize) : Discarded;
        }
    }

    /// <summary>Determines whether a request is sector-aligned and inside the disk.</summary>
    /// <param name="offset">Byte offset.</param>
    /// <param name="length">Byte length.</param>
    /// <returns>Whether the request is valid.</returns>
    internal bool IsValid(long offset, long length) =>
        offset >= 0 && length >= 0 && offset % SectorSize == 0 && length % SectorSize == 0 && offset + length <= size;

    /// <summary>Reads aligned sectors.</summary>
    /// <param name="offset">Byte offset.</param>
    /// <param name="destination">Destination buffer.</param>
    internal void Read(long offset, Span<byte> destination)
    {
        _ = RandomAccess.Read(image, destination, offset);
        var first = offset / SectorSize;
        for (var index = 0; index < destination.Length / SectorSize; index++)
        {
            var sector = destination.Slice(index * SectorSize, SectorSize);
            if (_private.TryGetValue(first + index, out var bytes))
            {
                bytes.CopyTo(sector);
            }
            else if (_recorded.TryGetValue(first + index, out var at))
            {
                ReadRecorded(at, sector);
            }
        }
    }

    /// <summary>Writes aligned sectors.</summary>
    /// <param name="offset">Byte offset.</param>
    /// <param name="data">Written bytes.</param>
    /// <param name="fua">Force unit access flag.</param>
    internal void Write(long offset, ReadOnlySpan<byte> data, bool fua)
    {
        if (recording)
        {
            Apply(new(LogKind.Write, offset, data.Length, log.Write(offset, data, fua), fua));
            return;
        }

        var first = offset / SectorSize;
        for (var index = 0; index < data.Length / SectorSize; index++)
        {
            _private[first + index] = data.Slice(index * SectorSize, SectorSize).ToArray();
        }
    }

    /// <summary>Records a flush barrier.</summary>
    internal void Flush()
    {
        if (recording)
        {
            log.Mark(LogKind.Flush, 0, 0);
        }
    }

    /// <summary>Discards aligned sectors.</summary>
    /// <param name="offset">Byte offset.</param>
    /// <param name="length">Byte length.</param>
    internal void Trim(long offset, int length)
    {
        if (recording)
        {
            log.Mark(LogKind.Trim, offset, length);
            Apply(new(LogKind.Trim, offset, length, -1, false));
            return;
        }

        var first = offset / SectorSize;
        for (var index = 0; index < length / SectorSize; index++)
        {
            _private[first + index] = new byte[SectorSize];
        }
    }

    /// <summary>Reads one recorded sector or zeros for a discard.</summary>
    /// <param name="at">Data offset or the discard marker.</param>
    /// <param name="sector">Destination sector.</param>
    private void ReadRecorded(long at, Span<byte> sector)
    {
        if (at == Discarded)
        {
            sector.Clear();
            return;
        }

        log.Read(at, sector);
    }
}
