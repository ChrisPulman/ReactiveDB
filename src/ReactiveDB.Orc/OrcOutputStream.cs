// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text;

namespace ReactiveDB;

/// <summary>Appends raw bytes, packed bits or RLEv1 literals to one stripe stream.</summary>
/// <param name="budget">Combined stripe allocation guard.</param>
internal sealed class OrcOutputStream(OrcWriteBudget budget)
{
    /// <summary>Maximum number of values in a literal run.</summary>
    private const int RunLength = 128;

    /// <summary>Number of payload bits in a varint byte.</summary>
    private const int Shift = 7;

    /// <summary>Number of bits per octet.</summary>
    private const int Width = 8;

    /// <summary>Mutable storage permits backpatching literal lengths.</summary>
    private byte[] _bytes = [];

    /// <summary>Number of written bytes.</summary>
    private int _length;

    /// <summary>Current run header offset.</summary>
    private int _header;

    /// <summary>Values in the open run.</summary>
    private int _run;

    /// <summary>Pending packed bits.</summary>
    private int _bits;

    /// <summary>Number of pending bits.</summary>
    private int _bitCount;

    /// <summary>Gets the encoded payload.</summary>
    internal ReadOnlyMemory<byte> Written => _bytes.AsMemory(0, _length);

    /// <summary>Appends a Boolean in most-significant-bit order.</summary>
    /// <param name="value">Boolean value.</param>
    internal void Bit(bool value)
    {
        _bits = (_bits << 1) | (value ? 1 : 0);
        _bitCount++;
        if (_bitCount == Width)
        {
            FlushBits();
        }
    }

    /// <summary>Appends one byte literal.</summary>
    /// <param name="value">Two's complement or packed bits.</param>
    internal void Byte(byte value)
    {
        Literal();
        Reserve(1)[0] = value;
    }

    /// <summary>Appends a signed zigzag integer.</summary>
    /// <param name="value">Signed value.</param>
    internal void Signed(long value)
    {
        const int signBit = 63;
        Unsigned(unchecked((ulong)((value << 1) ^ (value >> signBit))));
    }

    /// <summary>Appends an unsigned integer literal.</summary>
    /// <param name="value">Value to encode.</param>
    internal void Unsigned(ulong value)
    {
        Literal();
        while (value >= RunLength)
        {
            Reserve(1)[0] = unchecked((byte)(value | RunLength));
            value >>= Shift;
        }

        Reserve(1)[0] = (byte)value;
    }

    /// <summary>Copies a raw payload before the producer can reuse its input.</summary>
    /// <param name="bytes">Payload to append.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal void Raw(ReadOnlySpan<byte> bytes) => bytes.CopyTo(Reserve(bytes.Length));

    /// <summary>Appends a strictly valid string directly as UTF-8.</summary>
    /// <param name="value">String to encode.</param>
    /// <returns>Payload length.</returns>
    /// <exception cref="InvalidDataException">The input contains an unpaired surrogate.</exception>
    internal int Text(string value)
    {
        try
        {
            var encoding = OrcWriteBudget.Utf8;
            return encoding.GetBytes(value, Reserve(encoding.GetByteCount(value)));
        }
        catch (EncoderFallbackException error)
        {
            throw new InvalidDataException("Invalid ORC text.", error);
        }
    }

    /// <summary>Pads the last partial octet.</summary>
    internal void Finish()
    {
        if (_bitCount != 0)
        {
            FlushBits();
        }
    }

    /// <summary>Reuses small buffers without retaining oversized stripes.</summary>
    internal void Reset()
    {
        const int retentionLimit = 65_536;
        if (_bytes.Length > retentionLimit)
        {
            _bytes = [];
        }

        _length = 0;
        _run = 0;
    }

    /// <summary>Commits a full or padded octet.</summary>
    private void FlushBits()
    {
        Byte((byte)(_bits << (Width - _bitCount)));
        _bits = 0;
        _bitCount = 0;
    }

    /// <summary>Starts or extends a run, whose header is the negative literal count.</summary>
    private void Literal()
    {
        if (_run == 0)
        {
            _header = _length;
            _ = Reserve(1);
        }

        _run++;
        _bytes[_header] = unchecked((byte)-_run);
        if (_run == RunLength)
        {
            _run = 0;
        }
    }

    /// <summary>Accounts for each encoded byte before growing the stream.</summary>
    /// <param name="count">Number of requested bytes.</param>
    /// <returns>Writable range.</returns>
    private Span<byte> Reserve(int count)
    {
        const int growthFactor = 2;
        const int initialSize = 64;
        budget.Consume(count);
        var start = _length;
        _length += count;
        if (_length > _bytes.Length)
        {
            Array.Resize(ref _bytes, Math.Max(_length, Math.Max(initialSize, Math.Min(OrcFile.MaxStreamBytes, _bytes.Length * growthFactor))));
        }

        return _bytes.AsSpan(start, count);
    }
}
