// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Text;

namespace ReactiveDB;

/// <summary>Legacy SQL digest compatibility; never used for security.</summary>
internal static class SqlMd5
{
    /// <summary>Strict UTF-8 encoding.</summary>
    private static readonly UTF8Encoding Utf8 = new(false, true);

    /// <summary>Round rotations.</summary>
    private static readonly int[] Rotations = [7, 12, 17, 22, 5, 9, 14, 20, 4, 11, 16, 23, 6, 10, 15, 21];

    /// <summary>RFC 1321 sine constants.</summary>
    private static readonly uint[] Constants =
    [
        0xd76aa478U, 0xe8c7b756U, 0x242070dbU, 0xc1bdceeeU, 0xf57c0fafU, 0x4787c62aU, 0xa8304613U, 0xfd469501U,
        0x698098d8U, 0x8b44f7afU, 0xffff5bb1U, 0x895cd7beU, 0x6b901122U, 0xfd987193U, 0xa679438eU, 0x49b40821U,
        0xf61e2562U, 0xc040b340U, 0x265e5a51U, 0xe9b6c7aaU, 0xd62f105dU, 0x02441453U, 0xd8a1e681U, 0xe7d3fbc8U,
        0x21e1cde6U, 0xc33707d6U, 0xf4d50d87U, 0x455a14edU, 0xa9e3e905U, 0xfcefa3f8U, 0x676f02d9U, 0x8d2a4c8aU,
        0xfffa3942U, 0x8771f681U, 0x6d9d6122U, 0xfde5380cU, 0xa4beea44U, 0x4bdecfa9U, 0xf6bb4b60U, 0xbebfbc70U,
        0x289b7ec6U, 0xeaa127faU, 0xd4ef3085U, 0x04881d05U, 0xd9d4d039U, 0xe6db99e5U, 0x1fa27cf8U, 0xc4ac5665U,
        0xf4292244U, 0x432aff97U, 0xab9423a7U, 0xfc93a039U, 0x655b59c3U, 0x8f0ccc92U, 0xffeff47dU, 0x85845dd1U,
        0x6fa87e4fU, 0xfe2ce6e0U, 0xa3014314U, 0x4e0811a1U, 0xf7537e82U, 0xbd3af235U, 0x2ad7d2bbU, 0xeb86d391U
    ];

    /// <summary>Formats a legacy digest.</summary>
    /// <param name="value">Text or binary input.</param>
    /// <returns>Lowercase hexadecimal digest.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static object Hex(object value) => Convert.ToHexStringLower(Digest(value));

    /// <summary>Returns the digest interpreted as an unsigned little-endian integer.</summary>
    /// <param name="value">Text or binary input.</param>
    /// <returns>Unsigned 128-bit number.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static object Number(object value) => BinaryPrimitives.ReadUInt128LittleEndian(Digest(value));

    /// <summary>Returns the last eight digest bytes as an unsigned little-endian integer.</summary>
    /// <param name="value">Text or binary input.</param>
    /// <returns>Unsigned 64-bit number.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static object Lower(object value) => BinaryPrimitives.ReadUInt64LittleEndian(Digest(value).AsSpan(sizeof(ulong)));

    /// <summary>Returns the first eight digest bytes as an unsigned little-endian integer.</summary>
    /// <param name="value">Text or binary input.</param>
    /// <returns>Unsigned 64-bit number.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static object Upper(object value) => BinaryPrimitives.ReadUInt64LittleEndian(Digest(value));

    /// <summary>Computes the RFC 1321 compression function.</summary>
    /// <param name="value">Text or binary input.</param>
    /// <returns>Sixteen digest bytes.</returns>
    private static byte[] Digest(object value)
    {
        const int blockBytes = 64;
        const int lengthBytes = 8;
        const int bitsPerByte = 8;
        const int paddingMarker = 128;
        var input = value is string text ? (ReadOnlySpan<byte>)Utf8.GetBytes(text) : SqlBlob.Bytes(value);
        var padded = new byte[checked((((input.Length + lengthBytes) / blockBytes) + 1) * blockBytes)];
        input.CopyTo(padded);
        padded[input.Length] = paddingMarker;
        BinaryPrimitives.WriteUInt64LittleEndian(padded.AsSpan(padded.Length - lengthBytes), (ulong)input.Length * bitsPerByte);
        uint[] state = [0x67452301U, 0xefcdab89U, 0x98badcfeU, 0x10325476U];
        for (var offset = 0; offset < padded.Length; offset += blockBytes)
        {
            Compress(padded.AsSpan(offset), state);
        }

        var digest = new byte[state.Length * sizeof(uint)];
        for (var word = 0; word < state.Length; word++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(digest.AsSpan(word * sizeof(uint)), state[word]);
        }

        return digest;
    }

    /// <summary>Compresses one block into the running state.</summary>
    /// <param name="block">Block bytes.</param>
    /// <param name="state">Running digest state.</param>
    private static void Compress(ReadOnlySpan<byte> block, uint[] state)
    {
        const int rounds = 64;
        const int phaseRounds = 16;
        const int rotationCount = 4;
        const int lastWord = 3;
        var a = state[0];
        var b = state[1];
        var c = state[2];
        var d = state[lastWord];
        for (var round = 0; round < rounds; round++)
        {
            var (mixed, index) = Mix(round, b, c, d);
            var word = BinaryPrimitives.ReadUInt32LittleEndian(block[(index * sizeof(uint))..]);
            var sum = unchecked(a + mixed + Constants[round] + word);
            var rotation = Rotations[((round / phaseRounds) * rotationCount) + (round % rotationCount)];
            var next = unchecked(b + BitOperations.RotateLeft(sum, rotation));
            a = d;
            d = c;
            c = b;
            b = next;
        }

        state[0] = unchecked(state[0] + a);
        state[1] = unchecked(state[1] + b);
        state[2] = unchecked(state[2] + c);
        state[lastWord] = unchecked(state[lastWord] + d);
    }

    /// <summary>Selects the phase Boolean function and message index.</summary>
    /// <param name="round">Round index.</param>
    /// <param name="b">Second state word.</param>
    /// <param name="c">Third state word.</param>
    /// <param name="d">Fourth state word.</param>
    /// <returns>Boolean result and message word index.</returns>
    private static (uint Mixed, int Index) Mix(int round, uint b, uint c, uint d)
    {
        const int phaseRounds = 16;
        const int secondEnd = 32;
        const int thirdEnd = 48;
        const int secondMultiplier = 5;
        const int thirdMultiplier = 3;
        const int thirdOffset = 5;
        const int fourthMultiplier = 7;
        if (round < phaseRounds)
        {
            return ((b & c) | (~b & d), round);
        }

        if (round < secondEnd)
        {
            return ((d & b) | (~d & c), ((secondMultiplier * round) + 1) % phaseRounds);
        }

        return round < thirdEnd
            ? (b ^ c ^ d, ((thirdMultiplier * round) + thirdOffset) % phaseRounds)
            : (c ^ (b | ~d), (fourthMultiplier * round) % phaseRounds);
    }
}
