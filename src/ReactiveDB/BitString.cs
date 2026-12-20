// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>An immutable, packed sequence of bits in most significant bit order.</summary>
public sealed partial class BitString : IEquatable<BitString>, IComparable<BitString>
{
    private const int BitsPerByte = 8;
    private const int HighBit = 128;
    private readonly byte[] _bytes;

    /// <summary>Initializes a sequence using an owned, validated buffer.</summary>
    /// <param name="bytes">The owned buffer.</param>
    /// <param name="length">The logical length.</param>
    internal BitString(byte[] bytes, int length)
    {
        _bytes = bytes;
        Length = length;
    }

    /// <summary>Gets the number of bits.</summary>
    public int Length { get; }

    /// <summary>Gets the packed byte count.</summary>
    public int ByteCount => _bytes.Length;

    /// <summary>Gets the packed bytes without copying.</summary>
    internal ReadOnlySpan<byte> Bytes => _bytes;

    /// <summary>Gets a bit by its zero-based position from the left.</summary>
    /// <param name="index">The bit position.</param>
    /// <returns>The bit value.</returns>
    public bool this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Length);
            return (_bytes[index / BitsPerByte] & (HighBit >> (index % BitsPerByte))) != 0;
        }
    }

    /// <summary>Parses binary digits, including an empty sequence.</summary>
    /// <param name="text">The binary digits.</param>
    /// <returns>The packed sequence.</returns>
    public static BitString Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        var bytes = new byte[(text.Length / BitsPerByte) + (text.Length % BitsPerByte == 0 ? 0 : 1)];
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '1')
            {
                bytes[i / BitsPerByte] |= (byte)(HighBit >> (i % BitsPerByte));
            }
            else if (text[i] != '0')
            {
                throw new FormatException("A bit string contains only binary digits.");
            }
        }

        return new BitString(bytes, text.Length);
    }

    /// <summary>Copies a minimally sized packed representation with zero low padding.</summary>
    /// <param name="bytes">The packed bytes.</param>
    /// <param name="length">The logical bit length.</param>
    /// <returns>The immutable sequence.</returns>
    public static BitString FromBytes(ReadOnlySpan<byte> bytes, int length)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        var required = (length / BitsPerByte) + (length % BitsPerByte == 0 ? 0 : 1);
        if (bytes.Length != required)
        {
            throw new ArgumentException("The byte count must be minimal for the bit length.", nameof(bytes));
        }

        var remainder = length % BitsPerByte;
        if (remainder != 0 && (bytes[^1] & ((1 << (BitsPerByte - remainder)) - 1)) != 0)
        {
            throw new ArgumentException("Unused low bits must be zero.", nameof(bytes));
        }

        return new BitString(bytes.ToArray(), length);
    }

    /// <summary>Returns an independent copy of the packed bytes.</summary>
    /// <returns>The packed representation.</returns>
    public byte[] ToByteArray() => (byte[])_bytes.Clone();

    /// <inheritdoc/>
    public override string ToString() => string.Create(Length, this, static (characters, value) =>
    {
        for (var i = 0; i < characters.Length; i++)
        {
            characters[i] = (value._bytes[i / BitsPerByte] & (HighBit >> (i % BitsPerByte))) == 0 ? '0' : '1';
        }
    });

    /// <inheritdoc/>
    public bool Equals(BitString? other) => other is not null && Length == other.Length && Bytes.SequenceEqual(other.Bytes);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is BitString other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Length);
        hash.AddBytes(Bytes);
        return hash.ToHashCode();
    }

    /// <inheritdoc/>
    public int CompareTo(BitString? other)
    {
        if (other is null)
        {
            return 1;
        }

        var commonLength = Math.Min(Length, other.Length);
        var fullBytes = commonLength / BitsPerByte;
        var comparison = Bytes[..fullBytes].SequenceCompareTo(other.Bytes[..fullBytes]);
        if (comparison != 0)
        {
            return comparison;
        }

        var remainder = commonLength % BitsPerByte;
        if (remainder != 0)
        {
            var shift = BitsPerByte - remainder;
            comparison = (_bytes[fullBytes] >> shift).CompareTo(other._bytes[fullBytes] >> shift);
        }

        return comparison != 0 ? comparison : Length.CompareTo(other.Length);
    }

    /// <summary>Tests value equality.</summary>
    public static bool operator ==(BitString? left, BitString? right) => ReferenceEquals(left, right) || (left?.Equals(right) ?? false);

    /// <summary>Tests value inequality.</summary>
    public static bool operator !=(BitString? left, BitString? right) => !(left == right);

    /// <summary>Tests ordinal ordering.</summary>
    public static bool operator <(BitString? left, BitString? right) => left is null ? right is not null : left.CompareTo(right) < 0;

    /// <summary>Tests ordinal ordering.</summary>
    public static bool operator >(BitString? left, BitString? right) => right < left;

    /// <summary>Tests inclusive ordinal ordering.</summary>
    public static bool operator <=(BitString? left, BitString? right) => !(left > right);

    /// <summary>Tests inclusive ordinal ordering.</summary>
    public static bool operator >=(BitString? left, BitString? right) => !(left < right);
}
