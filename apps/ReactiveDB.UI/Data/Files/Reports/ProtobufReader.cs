// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Buffers.Binary;

namespace ReactiveDB.UI.Data.Files.Reports;

/// <summary>Reads the fields of one protocol buffer message.</summary>
/// <param name="data">Message.</param>
internal ref struct ProtobufReader(ReadOnlySpan<byte> data)
{
    /// <summary>Bits of a tag that hold the kind of the value.</summary>
    private const int KindBits = 3;

    /// <summary>Bits of a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>Kind of a number with a variable length.</summary>
    private const ulong Varying = 0;

    /// <summary>Kind of a number of eight bytes.</summary>
    private const ulong Eight = 1;

    /// <summary>Kind of a value after its length.</summary>
    private const ulong Counted = 2;

    /// <summary>Kind of a number of four bytes.</summary>
    private const ulong Four = 5;

    /// <summary>Unread data.</summary>
    private ReadOnlySpan<byte> _rest = data;

    /// <summary>Gets the number of the current field.</summary>
    internal int Field { get; private set; }

    /// <summary>Gets the value of a number, or the bits of a floating-point number.</summary>
    internal ulong Number { get; private set; }

    /// <summary>Gets the value of a text, a message, or a list of numbers.</summary>
    internal ReadOnlySpan<byte> Bytes { get; private set; }

    /// <summary>Reads the next field.</summary>
    /// <returns>Whether there was one.</returns>
    /// <exception cref="InvalidDataException">The message is damaged.</exception>
    internal bool Read()
    {
        const ulong kindMask = (1 << KindBits) - 1;
        if (_rest.IsEmpty)
        {
            return false;
        }

        var tag = Varint();
        Field = (int)(tag >> KindBits);
        Number = 0;
        Bytes = default;
        switch (tag & kindMask)
        {
            case Varying:
            {
                Number = Varint();
                return true;
            }

            case Eight:
            {
                Number = BinaryPrimitives.ReadUInt64LittleEndian(Take(sizeof(ulong)));
                return true;
            }

            case Counted:
            {
                Bytes = Take(Varint());
                return true;
            }

            case Four:
            {
                Number = BinaryPrimitives.ReadUInt32LittleEndian(Take(sizeof(uint)));
                return true;
            }

            default:
                throw new InvalidDataException("The message has an unknown kind of value.");
        }
    }

    /// <summary>Reads a number with a variable length.</summary>
    /// <returns>The number.</returns>
    /// <exception cref="InvalidDataException">The number is too long.</exception>
    private ulong Varint()
    {
        const int bits = 7;
        const int continues = 1 << bits;
        var value = 0UL;
        for (var shift = 0; shift < sizeof(ulong) * ByteBits; shift += bits)
        {
            var next = Take(1)[0];
            value |= (ulong)(next & (continues - 1)) << shift;
            if (next < continues)
            {
                return value;
            }
        }

        throw new InvalidDataException("The message has a damaged number.");
    }

    /// <summary>Takes bytes from the message.</summary>
    /// <param name="count">Number of bytes.</param>
    /// <returns>The bytes.</returns>
    /// <exception cref="InvalidDataException">The message is too short.</exception>
    private ReadOnlySpan<byte> Take(ulong count)
    {
        if (count > (ulong)_rest.Length)
        {
            throw new InvalidDataException("The message ends too early.");
        }

        var bytes = _rest[..(int)count];
        _rest = _rest[(int)count..];
        return bytes;
    }
}
