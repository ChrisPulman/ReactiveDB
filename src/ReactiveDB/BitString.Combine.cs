// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;
using System.Runtime.InteropServices;

namespace ReactiveDB;

/// <summary>Combines packed words and partial tails.</summary>
public sealed partial class BitString
{
    /// <summary>Combines equally sized immutable bit strings.</summary>
    /// <param name="left">The left operand.</param>
    /// <param name="right">The right operand.</param>
    /// <param name="operation">The bitwise operation.</param>
    /// <returns>A new immutable result.</returns>
    /// <exception cref="FormatException">The logical lengths differ.</exception>
    internal static BitString Combine(BitString left, BitString right, string operation)
    {
        if (left.Length != right.Length)
        {
            throw new FormatException("Bit strings must have equal lengths.");
        }

        var bytes = left.Bytes.ToArray();
        CombineInto(bytes, right.Bytes, operation);
        return new(bytes, left.Length);
    }

    /// <summary>Combines packed bytes into an owned accumulator.</summary>
    /// <param name="destination">The owned accumulator.</param>
    /// <param name="right">The right operand with matching length and padding.</param>
    /// <param name="operation">AND, OR, or default XOR.</param>
    internal static void CombineInto(Span<byte> destination, ReadOnlySpan<byte> right, string operation)
    {
        if (destination.Length >= Vector<byte>.Count)
        {
            var blocks = MemoryMarshal.Cast<byte, Vector<byte>>(destination);
            CombineVectors(blocks, MemoryMarshal.Cast<byte, Vector<byte>>(right), operation);
            var consumed = blocks.Length * Vector<byte>.Count;
            destination = destination[consumed..];
            right = right[consumed..];
        }

        var words = MemoryMarshal.Cast<byte, ulong>(destination);
        var rightWords = MemoryMarshal.Cast<byte, ulong>(right);
        var tailStart = words.Length * sizeof(ulong);
        switch (operation)
        {
            case "&":
            {
                for (var i = 0; i < words.Length; i++)
                {
                    words[i] &= rightWords[i];
                }

                for (var i = tailStart; i < destination.Length; i++)
                {
                    destination[i] &= right[i];
                }

                break;
            }

            case "|":
            {
                for (var i = 0; i < words.Length; i++)
                {
                    words[i] |= rightWords[i];
                }

                for (var i = tailStart; i < destination.Length; i++)
                {
                    destination[i] |= right[i];
                }

                break;
            }

            default:
            {
                for (var i = 0; i < words.Length; i++)
                {
                    words[i] ^= rightWords[i];
                }

                for (var i = tailStart; i < destination.Length; i++)
                {
                    destination[i] ^= right[i];
                }

                break;
            }
        }
    }

    /// <summary>Applies the operation to complete native vector blocks.</summary>
    /// <param name="words">Writable accumulator.</param>
    /// <param name="rightWords">Matching operand blocks.</param>
    /// <param name="operation">Bitwise operation.</param>
    private static void CombineVectors(Span<Vector<byte>> words, ReadOnlySpan<Vector<byte>> rightWords, string operation)
    {
        switch (operation)
        {
            case "&":
            {
                for (var i = 0; i < words.Length; i++)
                {
                    words[i] &= rightWords[i];
                }

                break;
            }

            case "|":
            {
                for (var i = 0; i < words.Length; i++)
                {
                    words[i] |= rightWords[i];
                }

                break;
            }

            default:
            {
                for (var i = 0; i < words.Length; i++)
                {
                    words[i] ^= rightWords[i];
                }

                break;
            }
        }
    }
}
