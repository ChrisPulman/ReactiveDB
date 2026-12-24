// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Parquet split block Bloom filter over raw physical value bytes.</summary>
/// <remarks>Synchronize calls to <see cref="Add"/> with other readers and writers. Exported bytes are copies.</remarks>
[System.Diagnostics.DebuggerDisplay("{_bytes.Length} bytes")]
public sealed class ParquetBloomFilter
{
    /// <summary>Algorithm constant.</summary>
    private const int ThirdLaneOffset = 16;

    /// <summary>Algorithm constant.</summary>
    private const int FourthRotation = 18;

    /// <summary>Algorithm constant.</summary>
    private const int AvalancheShift = 33;

    /// <summary>Algorithm constant.</summary>
    private const int BitsPerByte = 8;

    /// <summary>Algorithm constant.</summary>
    private const int FourthLaneOffset = 24;

    /// <summary>Algorithm constant.</summary>
    private const int RoundRotation = 31;

    /// <summary>Algorithm constant.</summary>
    private const int SecondRotation = 7;

    /// <summary>Algorithm constant.</summary>
    private const int ThirdRotation = 12;

    /// <summary>Algorithm constant.</summary>
    private const int BlockSize = 32;

    /// <summary>Algorithm constant.</summary>
    private const int WordRotation = 23;

    /// <summary>Algorithm constant.</summary>
    private const int ByteRotation = 11;

    /// <summary>Algorithm constant.</summary>
    private const int MaximumBytes = 134_217_728;

    /// <summary>Algorithm constant.</summary>
    private const int WordBytes = 4;

    /// <summary>Algorithm constant.</summary>
    private const int MaskShift = 27;

    /// <summary>Algorithm constant.</summary>
    private const int MiddleAvalancheShift = 29;

    /// <summary>Hash prime.</summary>
    private const ulong Prime1 = 11_400_714_785_074_694_791UL;

    /// <summary>Hash prime.</summary>
    private const ulong Prime2 = 14_029_467_366_897_019_727UL;

    /// <summary>Hash prime.</summary>
    private const ulong Prime3 = 1_609_587_929_392_839_161UL;

    /// <summary>Hash prime.</summary>
    private const ulong Prime4 = 9_650_029_242_287_828_579UL;

    /// <summary>Hash prime.</summary>
    private const ulong Prime5 = 2_870_177_450_012_600_261UL;

    /// <summary>Specified lane multipliers.</summary>
    private static readonly uint[] Salts = [0x47b6137b, 0x44974d91, 0x8824ad5b, 0xa2b7289d, 0x705495c7, 0x2df1424b, 0x9efc4947, 0x5c6bfb31];

    /// <summary>Owned serialized blocks.</summary>
    private readonly byte[] _bytes;

    /// <summary>Initializes a new instance of the <see cref="ParquetBloomFilter"/> class.</summary>
    /// <param name="byteCount">Serialized block size.</param>
    /// <exception cref="ArgumentOutOfRangeException">Size is invalid.</exception>
    public ParquetBloomFilter(int byteCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(byteCount);
        if (byteCount > MaximumBytes || byteCount % BlockSize != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(byteCount));
        }

        _bytes = new byte[byteCount];
    }

    /// <summary>Gets the owned serialized blocks for internal writing.</summary>
    internal ReadOnlyMemory<byte> Blocks => _bytes;

    /// <summary>Reads serialized little endian blocks, without a Thrift header.</summary>
    /// <param name="blocks">Raw blocks.</param>
    /// <returns>An independently owned filter.</returns>
    public static ParquetBloomFilter FromBytes(byte[] blocks)
    {
        ArgumentNullException.ThrowIfNull(blocks);
        var filter = new ParquetBloomFilter(blocks.Length);
        blocks.CopyTo(filter._bytes, 0);
        return filter;
    }

    /// <summary>Returns an independent copy of serialized blocks.</summary>
    /// <returns>Little endian block bytes.</returns>
    public byte[] ToBytes() => (byte[])_bytes.Clone();

    /// <summary>Adds physical value bytes.</summary>
    /// <param name="value">Value encoded in Parquet physical format.</param>
    public void Add(byte[] value)
    {
        ArgumentNullException.ThrowIfNull(value);
        AddPhysical(value);
    }

    /// <summary>Tests membership. A positive result may be a false positive.</summary>
    /// <param name="value">Physical value bytes.</param>
    /// <returns>Whether the value may be present.</returns>
    public bool MightContain(byte[] value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var hash = Hash(value);
        var offset = BlockOffset(hash, _bytes.Length);
        return BlockContains(_bytes.AsSpan(offset, BlockSize), hash);
    }

    /// <summary>Calculates the byte offset of the block selected by a hash.</summary>
    /// <param name="hash">Hash of the physical value.</param>
    /// <param name="byteCount">Validated serialized filter size.</param>
    /// <returns>Byte offset of the selected block.</returns>
    internal static int BlockOffset(ulong hash, int byteCount) =>
        (int)(((hash >> BlockSize) * (ulong)(byteCount / BlockSize)) >> BlockSize) * BlockSize;

    /// <summary>Tests whether a single serialized block may contain a hashed value.</summary>
    /// <param name="block">One serialized 32-byte block.</param>
    /// <param name="hash">Hash of the physical value.</param>
    /// <returns>Whether every required bit is present.</returns>
    internal static bool BlockContains(ReadOnlySpan<byte> block, ulong hash)
    {
        for (var i = 0; i < BitsPerByte; i++)
        {
            var bit = unchecked((uint)hash * Salts[i]) >> MaskShift;
            if ((block[(i * WordBytes) + (int)(bit / BitsPerByte)] & (1 << (int)(bit % BitsPerByte))) == 0)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Computes XXH64 with seed zero.</summary>
    /// <param name="data">Physical bytes.</param>
    /// <returns>Hash.</returns>
    internal static ulong Hash(ReadOnlySpan<byte> data)
    {
        static ulong Rotate(ulong x, int n) => System.Numerics.BitOperations.RotateLeft(x, n);
        static ulong Round(ulong a, ulong b) => unchecked(System.Numerics.BitOperations.RotateLeft(a + (b * Prime2), RoundRotation) * Prime1);
        ulong h;
        var i = 0;
        unchecked
        {
            if (data.Length >= BlockSize)
            {
                var a = Prime1 + Prime2;
                var b = Prime2;
                ulong c = 0;
                var d = 0UL - Prime1;
                do
                {
                    a = Round(a, System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(data[i..]));
                    b = Round(b, System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(data[(i + BitsPerByte)..]));
                    c = Round(c, System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(data[(i + ThirdLaneOffset)..]));
                    d = Round(d, System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(data[(i + FourthLaneOffset)..]));
                    i += BlockSize;
                }
                while (i <= data.Length - BlockSize);
                h = Rotate(a, 1) + Rotate(b, SecondRotation) + Rotate(c, ThirdRotation) + Rotate(d, FourthRotation);
                foreach (var v in new[] { a, b, c, d })
                {
                    h = ((h ^ Round(0, v)) * Prime1) + Prime4;
                }
            }
            else
            {
                h = Prime5;
            }

            h += (ulong)data.Length;
            while (i <= data.Length - BitsPerByte)
            {
                h = (Rotate(h ^ Round(0, System.Buffers.Binary.BinaryPrimitives.ReadUInt64LittleEndian(data[i..])), MaskShift) * Prime1) + Prime4;
                i += BitsPerByte;
            }

            if (i <= data.Length - WordBytes)
            {
                h = (Rotate(h ^ (System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(data[i..]) * Prime1), WordRotation) * Prime2) + Prime3;
                i += WordBytes;
            }

            while (i < data.Length)
            {
                h = Rotate(h ^ (data[i] * Prime5), ByteRotation) * Prime1;
                i++;
            }

            h ^= h >> AvalancheShift;
            h *= Prime2;
            h ^= h >> MiddleAvalancheShift;
            h *= Prime3;
            return h ^ (h >> BlockSize);
        }
    }

    /// <summary>Adds a value encoded in Parquet physical format.</summary>
    /// <param name="value">Physical value bytes.</param>
    internal void AddPhysical(ReadOnlySpan<byte> value)
    {
        var hash = Hash(value);
        var offset = BlockOffset(hash, _bytes.Length);
        for (var i = 0; i < BitsPerByte; i++)
        {
            var bit = unchecked((uint)hash * Salts[i]) >> MaskShift;
            _bytes[offset + (i * WordBytes) + (int)(bit / BitsPerByte)] |= (byte)(1 << (int)(bit % BitsPerByte));
        }
    }
}
