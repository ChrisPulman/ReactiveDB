// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB;

/// <summary>Computes the cumulative checksum used by SQLite write-ahead logs.</summary>
internal record struct SqliteWalChecksum
{
    /// <summary>Bytes per input word.</summary>
    private const int Word = sizeof(uint);

    /// <summary>First running sum.</summary>
    private uint _first;

    /// <summary>Second running sum.</summary>
    private uint _second;

    /// <summary>Appends bytes to the rolling checksum.</summary>
    /// <param name="bytes">Input whose length is a multiple of eight bytes.</param>
    /// <param name="bigEndian">Whether input words use big-endian byte order.</param>
    internal void Append(ReadOnlySpan<byte> bytes, bool bigEndian)
    {
        var first = _first;
        var second = _second;
        var words = System.Runtime.InteropServices.MemoryMarshal.Cast<byte, uint>(bytes);
        const int stride = 2;
        if (bigEndian == BitConverter.IsLittleEndian)
        {
            for (var i = 0; i < words.Length; i += stride)
            {
                first = unchecked(first + BinaryPrimitives.ReverseEndianness(words[i]) + second);
                second = unchecked(second + BinaryPrimitives.ReverseEndianness(words[i + 1]) + first);
            }
        }
        else
        {
            for (var i = 0; i < words.Length; i += stride)
            {
                first = unchecked(first + words[i] + second);
                second = unchecked(second + words[i + 1] + first);
            }
        }

        _first = first;
        _second = second;
    }

    /// <summary>Checks the current value against an encoded WAL checksum.</summary>
    /// <param name="checksum">Eight bytes containing two big-endian checksum words.</param>
    /// <returns>Whether both checksum words match.</returns>
    internal readonly bool Matches(ReadOnlySpan<byte> checksum) =>
        BinaryPrimitives.ReadUInt32BigEndian(checksum) == _first
        && BinaryPrimitives.ReadUInt32BigEndian(checksum[Word..]) == _second;
}
