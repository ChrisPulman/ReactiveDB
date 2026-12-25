// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace ReactiveDB.UI.Data.Results;

/// <summary>A growing buffer for encoded rows.</summary>
internal sealed class CellWriter
{
    /// <summary>First buffer size.</summary>
    private const int InitialBytes = 4096;

    /// <summary>Largest variable-length integer.</summary>
    private const int VariableBytes = 10;

    /// <summary>Bits stored in each byte of a variable-length integer.</summary>
    private const int VariableBits = 7;

    /// <summary>Marks another byte of a variable-length integer.</summary>
    private const byte More = 0x80;

    /// <summary>Encoded bytes and free space.</summary>
    private byte[] _buffer = new byte[InitialBytes];

    /// <summary>Gets the number of encoded bytes.</summary>
    internal int Count { get; private set; }

    /// <summary>Gets the encoded bytes.</summary>
    internal ReadOnlySpan<byte> Written => _buffer.AsSpan(0, Count);

    /// <summary>Removes everything after a position, such as an incomplete row.</summary>
    /// <param name="count">Bytes to keep.</param>
    internal void Truncate(int count) => Count = count;

    /// <summary>Removes every byte and releases a buffer enlarged by one huge value.</summary>
    /// <param name="retained">Largest buffer to keep.</param>
    internal void Clear(int retained)
    {
        Count = 0;
        if (_buffer.Length > retained)
        {
            _buffer = new byte[InitialBytes];
        }
    }

    /// <summary>Appends one byte.</summary>
    /// <param name="value">Byte.</param>
    internal void Byte(byte value)
    {
        Reserve(1)[0] = value;
        Count++;
    }

    /// <summary>Appends an unsigned integer that uses few bytes when it is small.</summary>
    /// <param name="value">Integer.</param>
    internal void Unsigned(ulong value)
    {
        var target = Reserve(VariableBytes);
        var length = 0;
        while (value >= More)
        {
            target[length] = (byte)(value | More);
            value >>= VariableBits;
            length++;
        }

        target[length] = (byte)value;
        Count += length + 1;
    }

    /// <summary>Appends a signed integer that uses few bytes when it is close to zero.</summary>
    /// <param name="value">Integer.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Signed(long value) => Unsigned((ulong)((value << 1) ^ (value >> 63)));

    /// <summary>Appends the memory of a value.</summary>
    /// <typeparam name="T">Value type without references.</typeparam>
    /// <param name="value">Value.</param>
    internal void Raw<T>(T value)
        where T : unmanaged
    {
        var size = Unsafe.SizeOf<T>();
        MemoryMarshal.Write(Reserve(size), in value);
        Count += size;
    }

    /// <summary>Appends bytes after their length.</summary>
    /// <param name="value">Bytes.</param>
    internal void Bytes(ReadOnlySpan<byte> value)
    {
        Unsigned((ulong)value.Length);
        value.CopyTo(Reserve(value.Length));
        Count += value.Length;
    }

    /// <summary>Appends UTF-8 text after its length.</summary>
    /// <param name="value">Text without unpaired surrogates.</param>
    internal void Text(string value)
    {
        var length = Encoding.UTF8.GetByteCount(value);
        Unsigned((ulong)length);
        _ = Encoding.UTF8.GetBytes(value, Reserve(length));
        Count += length;
    }

    /// <summary>Makes room at the end.</summary>
    /// <param name="size">Bytes needed.</param>
    /// <returns>Free space of at least that size.</returns>
    private Span<byte> Reserve(int size)
    {
        if (_buffer.Length - Count < size)
        {
            Array.Resize(ref _buffer, checked((int)Math.Max((long)Count + size, Math.Min(Array.MaxLength, (long)_buffer.Length << 1))));
        }

        return _buffer.AsSpan(Count);
    }
}
