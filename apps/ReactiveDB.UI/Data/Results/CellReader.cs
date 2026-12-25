// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;

namespace ReactiveDB.UI.Data.Results;

/// <summary>Reads encoded rows in order.</summary>
/// <param name="data">Encoded bytes.</param>
internal ref struct CellReader(ReadOnlySpan<byte> data)
{
    /// <summary>Bits stored in each byte of a variable-length integer.</summary>
    private const int VariableBits = 7;

    /// <summary>Marks another byte of a variable-length integer.</summary>
    private const byte More = 0x80;

    /// <summary>Encoded bytes that were not read yet.</summary>
    private ReadOnlySpan<byte> _rest = data;

    /// <summary>Reads one byte.</summary>
    /// <returns>The byte.</returns>
    internal byte Byte()
    {
        var value = _rest[0];
        _rest = _rest[1..];
        return value;
    }

    /// <summary>Reads a variable-length unsigned integer.</summary>
    /// <returns>The integer.</returns>
    internal ulong Unsigned()
    {
        ulong result = 0;
        var index = 0;
        byte part;
        do
        {
            part = _rest[index];
            result |= (ulong)(part & ~More) << (index * VariableBits);
            index++;
        }
        while (part >= More);
        _rest = _rest[index..];
        return result;
    }

    /// <summary>Reads a variable-length signed integer.</summary>
    /// <returns>The integer.</returns>
    internal long Signed()
    {
        var value = Unsigned();
        return (long)(value >> 1) ^ -(long)(value & 1);
    }

    /// <summary>Reads a length or count.</summary>
    /// <returns>The nonnegative number.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal int Length() => checked((int)Unsigned());

    /// <summary>Reads the memory of a value.</summary>
    /// <typeparam name="T">Value type without references.</typeparam>
    /// <returns>The value.</returns>
    internal T Raw<T>()
        where T : unmanaged
    {
        var value = MemoryMarshal.Read<T>(_rest);
        _rest = _rest[Unsafe.SizeOf<T>()..];
        return value;
    }

    /// <summary>Reads bytes after their length.</summary>
    /// <returns>Bytes that stay valid while the page is in memory.</returns>
    internal ReadOnlySpan<byte> Bytes()
    {
        var length = Length();
        var value = _rest[..length];
        _rest = _rest[length..];
        return value;
    }

    /// <summary>Reads UTF-8 text.</summary>
    /// <returns>The text.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal string Text() => Encoding.UTF8.GetString(Bytes());
}
