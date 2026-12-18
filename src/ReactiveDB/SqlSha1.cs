// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;
using System.Numerics;
using System.Text;

namespace ReactiveDB;

/// <summary>Managed SHA-1 compatibility digest.</summary>
internal static class SqlSha1
{
    /// <summary>Bytes per compression block.</summary>
    private const int BlockBytes = 64;

    /// <summary>Third digest word.</summary>
    private const int Third = 2;

    /// <summary>Fourth digest word.</summary>
    private const int Fourth = 3;

    /// <summary>Fifth digest word.</summary>
    private const int Fifth = 4;

    /// <summary>Strict UTF-8 encoder.</summary>
    private static readonly UTF8Encoding Utf8 = new(false, true);

    /// <summary>Hashes strict UTF-8 text or raw bytes for legacy SQL comparisons only.</summary>
    /// <param name="value">Text or binary operand.</param>
    /// <returns>Lowercase hexadecimal digest.</returns>
    internal static string Hash(object value)
    {
        const int shortTextBytes = 512;
        if (value is not string text)
        {
            return Digest(SqlBlob.Bytes(value));
        }

        var length = Utf8.GetByteCount(text);
        Span<byte> buffer = length <= shortTextBytes ? stackalloc byte[length] : new byte[length];
        _ = Utf8.GetBytes(text, buffer);
        return Digest(buffer);
    }

    /// <summary>Processes full blocks directly and pads only the remaining bytes.</summary>
    /// <param name="input">Input bytes.</param>
    /// <returns>Lowercase digest.</returns>
    private static string Digest(ReadOnlySpan<byte> input)
    {
        const int bitsPerByte = 8;
        const byte marker = 128;
        const int lengthOffset = BlockBytes - sizeof(ulong);
        Span<uint> state = [0x67452301U, 0xefcdab89U, 0x98badcfeU, 0x10325476U, 0xc3d2e1f0U];
        var bitLength = (ulong)input.Length * bitsPerByte;
        while (input.Length >= BlockBytes)
        {
            Compress(input, state);
            input = input[BlockBytes..];
        }

        Span<byte> tail = stackalloc byte[BlockBytes];
        tail.Clear();
        input.CopyTo(tail);
        tail[input.Length] = marker;
        if (input.Length >= lengthOffset)
        {
            Compress(tail, state);
            tail.Clear();
        }

        BinaryPrimitives.WriteUInt64BigEndian(tail[lengthOffset..], bitLength);
        Compress(tail, state);
        return $"{state[0]:x8}{state[1]:x8}{state[Third]:x8}{state[Fourth]:x8}{state[Fifth]:x8}";
    }

    /// <summary>Applies the eighty rounds defined in FIPS 180-4 section 6.1.</summary>
    /// <param name="block">At least one complete block.</param>
    /// <param name="state">Running five-word digest.</param>
    private static void Compress(ReadOnlySpan<byte> block, Span<uint> state)
    {
        const int rounds = 80;
        const int blockWords = BlockBytes / sizeof(uint);
        const int firstTap = 3;
        const int secondTap = 8;
        const int thirdTap = 14;
        const int rotateA = 5;
        const int rotateB = 30;
        Span<uint> words = stackalloc uint[rounds];
        for (var i = 0; i < blockWords; i++)
        {
            words[i] = BinaryPrimitives.ReadUInt32BigEndian(block[(i * sizeof(uint))..]);
        }

        for (var i = blockWords; i < rounds; i++)
        {
            words[i] = BitOperations.RotateLeft(words[i - firstTap] ^ words[i - secondTap] ^ words[i - thirdTap] ^ words[i - blockWords], 1);
        }

        var a = state[0];
        var b = state[1];
        var c = state[Third];
        var d = state[Fourth];
        var e = state[Fifth];
        for (var i = 0; i < rounds; i++)
        {
            var next = unchecked(BitOperations.RotateLeft(a, rotateA) + Round(i, b, c, d) + e + words[i]);
            e = d;
            d = c;
            c = BitOperations.RotateLeft(b, rotateB);
            b = a;
            a = next;
        }

        state[0] = unchecked(state[0] + a);
        state[1] = unchecked(state[1] + b);
        state[Third] = unchecked(state[Third] + c);
        state[Fourth] = unchecked(state[Fourth] + d);
        state[Fifth] = unchecked(state[Fifth] + e);
    }

    /// <summary>Combines the round function with its additive constant.</summary>
    /// <param name="index">Round number.</param>
    /// <param name="b">Second word.</param>
    /// <param name="c">Third word.</param>
    /// <param name="d">Fourth word.</param>
    /// <returns>The sum modulo two to the power of 32.</returns>
    private static uint Round(int index, uint b, uint c, uint d)
    {
        const int parity = 20;
        const int majority = 40;
        const int finalParity = 60;
        const uint chooseConstant = 0x5a827999U;
        const uint parityConstant = 0x6ed9eba1U;
        const uint majorityConstant = 0x8f1bbcdcU;
        const uint finalConstant = 0xca62c1d6U;
        return index switch
        {
            < parity => unchecked(((b & c) | (~b & d)) + chooseConstant),
            < majority => unchecked((b ^ c ^ d) + parityConstant),
            < finalParity => unchecked(((b & c) | (b & d) | (c & d)) + majorityConstant),
            _ => unchecked((b ^ c ^ d) + finalConstant),
        };
    }
}
