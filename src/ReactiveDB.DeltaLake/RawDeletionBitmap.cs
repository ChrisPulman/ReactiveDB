// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.IO.Hashing;
using System.Numerics;

namespace ReactiveDB;

/// <summary>Validates a serialized 64-bit position bitmap and keeps its compact containers.</summary>
internal sealed class RawDeletionBitmap
{
    /// <summary>Bytes around the bitmap: a big-endian length and a big-endian CRC-32.</summary>
    internal const int FrameOverhead = 8;

    /// <summary>Little-endian identifier of the portable 64-bit layout.</summary>
    private const uint Magic = 1_681_511_377;

    /// <summary>Bytes of a 32-bit value.</summary>
    private const int WordSize = 4;

    /// <summary>Bytes of a 16-bit value.</summary>
    private const int HalfSize = 2;

    /// <summary>Bits of a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>Bits of the low half of a position within one bitmap.</summary>
    private const int ContainerBits = 16;

    /// <summary>Bits of a position within one bitmap.</summary>
    private const int BitmapBits = 32;

    /// <summary>Positions covered by one container, and the largest container count.</summary>
    private const int ContainerRange = 65_536;

    /// <summary>Cookie of a bitmap with run containers.</summary>
    private const uint RunCookie = 12_347;

    /// <summary>Cookie of a bitmap without run containers.</summary>
    private const uint PlainCookie = 12_346;

    /// <summary>Container count from which a bitmap with runs stores offsets.</summary>
    private const int OffsetThreshold = 4;

    /// <summary>Largest cardinality stored as a sorted array.</summary>
    private const int MaximumArray = 4096;

    /// <summary>Bytes of an uncompressed container.</summary>
    private const int DenseSize = 8192;

    /// <summary>Bytes and bits of one dense word.</summary>
    private const int DenseWordBits = 64;

    /// <summary>Owned serialized bytes.</summary>
    private readonly byte[] _data;

    /// <summary>Validated containers in position order.</summary>
    private readonly List<Container> _containers = [];

    /// <summary>Next unread byte.</summary>
    private int _offset;

    /// <summary>Initializes a new instance of the <see cref="RawDeletionBitmap"/> class.</summary>
    /// <param name="data">Serialized bytes, whose ownership moves to the bitmap.</param>
    /// <param name="cardinality">Declared number of positions.</param>
    /// <exception cref="FormatException">The bytes are truncated, unordered or inconsistent.</exception>
    internal RawDeletionBitmap(byte[] data, long cardinality)
    {
        _data = data;
        if (ReadWord() != Magic)
        {
            throw new FormatException("The deletion vector does not use the portable 64-bit bitmap layout.");
        }

        var count = BinaryPrimitives.ReadInt64LittleEndian(_data.AsSpan(Take(sizeof(long))));
        long total = 0;
        long previous = -1;
        for (long index = 0; index < count; index++)
        {
            long key = ReadWord();
            if (key <= previous || key > int.MaxValue)
            {
                throw new FormatException("The deletion vector bitmap keys must be ascending 31-bit values.");
            }

            previous = key;
            total += ReadBitmap(key << BitmapBits);
        }

        if (count < 0 || _offset != data.Length || total != cardinality)
        {
            throw new FormatException("The deletion vector size or cardinality differs from its declaration.");
        }
    }

    /// <summary>Physical container encodings.</summary>
    private enum Encoding
    {
        /// <summary>Sorted 16-bit values.</summary>
        Sorted = 0,

        /// <summary>Start and length pairs.</summary>
        Runs = 1,

        /// <summary>One bit per position.</summary>
        Dense = 2,
    }

    /// <summary>Checks the length and checksum around a stored bitmap.</summary>
    /// <param name="frame">Big-endian length, bitmap and big-endian CRC-32.</param>
    /// <param name="cardinality">Declared number of positions.</param>
    /// <returns>The validated bitmap.</returns>
    /// <exception cref="FormatException">The frame is inconsistent or its checksum differs.</exception>
    internal static RawDeletionBitmap ParseFrame(byte[] frame, long cardinality)
    {
        var size = frame.Length - FrameOverhead;
        if (BinaryPrimitives.ReadInt32BigEndian(frame) != size)
        {
            throw new FormatException("The deletion vector length differs from its declaration.");
        }

        var data = frame.AsSpan(WordSize, size);
        if (Crc32.HashToUInt32(data) != BinaryPrimitives.ReadUInt32BigEndian(frame.AsSpan(WordSize + size)))
        {
            throw new FormatException("The deletion vector checksum does not match its content.");
        }

        return new(data.ToArray(), cardinality);
    }

    /// <summary>Enumerates positions in ascending order without expanding the containers.</summary>
    /// <returns>Zero-based row positions.</returns>
    internal IEnumerable<long> Positions()
    {
        foreach (var container in _containers)
        {
            var positions = container.Encoding switch
            {
                Encoding.Sorted => Sorted(container),
                Encoding.Runs => Runs(container),
                _ => Dense(container),
            };
            foreach (var position in positions)
            {
                yield return container.Start + position;
            }
        }
    }

    /// <summary>Reads one 32-bit bitmap and appends its containers.</summary>
    /// <param name="high">High position bits.</param>
    /// <returns>Number of positions.</returns>
    /// <exception cref="FormatException">The bitmap is malformed.</exception>
    private long ReadBitmap(long high)
    {
        var start = _offset;
        var size = ReadSize(out var hasRuns);
        var flags = Take(hasRuns ? (size + ByteBits - 1) / ByteBits : 0);
        var headers = Take(size * WordSize);
        var hasOffsets = !hasRuns || size >= OffsetThreshold;
        var offsets = Take(hasOffsets ? size * WordSize : 0);
        long total = 0;
        var previous = -1;
        for (var index = 0; index < size; index++)
        {
            var header = headers + (index * WordSize);
            var key = ReadHalf(header);
            if (key <= previous || (hasOffsets && BinaryPrimitives.ReadUInt32LittleEndian(_data.AsSpan(offsets + (index * WordSize))) != _offset - start))
            {
                throw new FormatException("The deletion vector containers are not in their declared order.");
            }

            previous = key;
            var cardinality = ReadHalf(header + HalfSize) + 1;
            ReadContainer(high | ((long)key << ContainerBits), cardinality, hasRuns && ((_data[flags + (index / ByteBits)] >> (index % ByteBits)) & 1) != 0);
            total += cardinality;
        }

        return total;
    }

    /// <summary>Reads the cookie and the container count of a bitmap.</summary>
    /// <param name="hasRuns">Whether run flags follow.</param>
    /// <returns>Number of containers.</returns>
    /// <exception cref="FormatException">The cookie or count is invalid.</exception>
    private int ReadSize(out bool hasRuns)
    {
        var cookie = ReadWord();
        hasRuns = (cookie & ushort.MaxValue) == RunCookie;
        if (!hasRuns && cookie != PlainCookie)
        {
            throw new FormatException("The deletion vector contains an unknown bitmap cookie.");
        }

        var count = hasRuns ? (cookie >> ContainerBits) + 1 : ReadWord();
        return count <= ContainerRange ? (int)count : throw new FormatException("The deletion vector bitmap has too many containers.");
    }

    /// <summary>Validates and appends one container.</summary>
    /// <param name="start">First position covered by the container.</param>
    /// <param name="cardinality">Declared number of positions.</param>
    /// <param name="isRun">Whether the container stores runs.</param>
    /// <exception cref="FormatException">The values are unordered or their count differs.</exception>
    private void ReadContainer(long start, int cardinality, bool isRun)
    {
        Container container;
        bool valid;
        if (isRun)
        {
            var count = ReadHalf(Take(HalfSize));
            container = new(start, Encoding.Runs, Take(count * WordSize), count);
            valid = CountRuns(container) == cardinality;
        }
        else if (cardinality <= MaximumArray)
        {
            container = new(start, Encoding.Sorted, Take(cardinality * HalfSize), cardinality);
            valid = IsSorted(container);
        }
        else
        {
            container = new(start, Encoding.Dense, Take(DenseSize), DenseSize / sizeof(ulong));
            valid = CountBits(container) == cardinality;
        }

        if (!valid)
        {
            throw new FormatException("A deletion vector container is unordered or has another cardinality.");
        }

        _containers.Add(container);
    }

    /// <summary>Counts the positions of ordered runs.</summary>
    /// <param name="container">Run container.</param>
    /// <returns>The number of positions, or a negative value for unordered or overlong runs.</returns>
    private int CountRuns(in Container container)
    {
        var total = 0;
        var previous = -1;
        for (var index = 0; index < container.Count; index++)
        {
            var offset = container.Offset + (index * WordSize);
            var first = ReadHalf(offset);
            var last = first + ReadHalf(offset + HalfSize);
            if (first <= previous || last > ushort.MaxValue)
            {
                return -1;
            }

            total += last - first + 1;
            previous = last;
        }

        return total;
    }

    /// <summary>Checks strictly ascending values.</summary>
    /// <param name="container">Sorted container.</param>
    /// <returns>Whether the container is ordered.</returns>
    private bool IsSorted(in Container container)
    {
        var previous = -1;
        for (var index = 0; index < container.Count; index++)
        {
            var value = ReadHalf(container.Offset + (index * HalfSize));
            if (value <= previous)
            {
                return false;
            }

            previous = value;
        }

        return true;
    }

    /// <summary>Counts set bits.</summary>
    /// <param name="container">Dense container.</param>
    /// <returns>The number of positions.</returns>
    private int CountBits(in Container container)
    {
        var total = 0;
        for (var index = 0; index < container.Count; index++)
        {
            total += BitOperations.PopCount(ReadDense(container.Offset, index));
        }

        return total;
    }

    /// <summary>Enumerates sorted values.</summary>
    /// <param name="container">Sorted container.</param>
    /// <returns>Relative positions.</returns>
    private IEnumerable<int> Sorted(Container container)
    {
        for (var index = 0; index < container.Count; index++)
        {
            yield return ReadHalf(container.Offset + (index * HalfSize));
        }
    }

    /// <summary>Enumerates runs.</summary>
    /// <param name="container">Run container.</param>
    /// <returns>Relative positions.</returns>
    private IEnumerable<int> Runs(Container container)
    {
        for (var index = 0; index < container.Count; index++)
        {
            var offset = container.Offset + (index * WordSize);
            var first = ReadHalf(offset);
            var length = ReadHalf(offset + HalfSize);
            for (var step = 0; step <= length; step++)
            {
                yield return first + step;
            }
        }
    }

    /// <summary>Enumerates set bits.</summary>
    /// <param name="container">Dense container.</param>
    /// <returns>Relative positions.</returns>
    private IEnumerable<int> Dense(Container container)
    {
        for (var index = 0; index < container.Count; index++)
        {
            for (var word = ReadDense(container.Offset, index); word != 0; word &= word - 1)
            {
                yield return (index * DenseWordBits) + BitOperations.TrailingZeroCount(word);
            }
        }
    }

    /// <summary>Reads one dense word.</summary>
    /// <param name="offset">Container offset.</param>
    /// <param name="index">Word index.</param>
    /// <returns>The word.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private ulong ReadDense(int offset, int index) => BinaryPrimitives.ReadUInt64LittleEndian(_data.AsSpan(offset + (index * sizeof(ulong))));

    /// <summary>Reads a 16-bit value from validated bytes.</summary>
    /// <param name="offset">Byte offset.</param>
    /// <returns>The value.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private int ReadHalf(int offset) => BinaryPrimitives.ReadUInt16LittleEndian(_data.AsSpan(offset));

    /// <summary>Consumes a 32-bit value.</summary>
    /// <returns>The value.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private uint ReadWord() => BinaryPrimitives.ReadUInt32LittleEndian(_data.AsSpan(Take(WordSize)));

    /// <summary>Consumes bytes after checking that they exist.</summary>
    /// <param name="count">Number of bytes.</param>
    /// <returns>Offset of the first byte.</returns>
    /// <exception cref="FormatException">The bitmap is truncated.</exception>
    private int Take(int count)
    {
        var start = _offset;
        if (_data.Length - start < count)
        {
            throw new FormatException("The deletion vector is truncated.");
        }

        _offset = start + count;
        return start;
    }

    /// <summary>Location of one validated container.</summary>
    /// <param name="Start">First position covered by the container.</param>
    /// <param name="Encoding">Physical encoding.</param>
    /// <param name="Offset">First byte.</param>
    /// <param name="Count">Number of values, runs or words.</param>
    private readonly record struct Container(long Start, Encoding Encoding, int Offset, int Count);
}
