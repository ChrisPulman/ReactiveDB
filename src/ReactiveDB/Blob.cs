// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB;

/// <summary>An immutable SQL binary value. Equality and ordering use the byte contents.</summary>
[System.Diagnostics.DebuggerDisplay("BLOB ({_bytes.Length} bytes)")]
public sealed class Blob : IEquatable<Blob>
{
    /// <summary>Width of a hexadecimal escape including its prefix.</summary>
    private const int EscapeLength = 4;

    /// <summary>Owned storage, never exposed for mutation.</summary>
    private readonly byte[] _bytes;

    /// <summary>Initializes a new instance of the <see cref="Blob"/> class.</summary>
    /// <param name="bytes">Owned binary payload.</param>
    internal Blob(byte[] bytes) => _bytes = bytes;

    /// <summary>Gets the bytes without allocating a copy.</summary>
    public ReadOnlySpan<byte> Bytes => _bytes;

    /// <inheritdoc/>
    public bool Equals(Blob? other) => other is not null && Bytes.SequenceEqual(other.Bytes);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => Equals(obj as Blob);

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        HashCode hash = default;
        hash.AddBytes(Bytes);
        return hash.ToHashCode();
    }

    /// <summary>Returns escaped ASCII suitable for a SQL binary literal.</summary>
    /// <returns>The encoded payload without surrounding quotation marks.</returns>
    public override string ToString()
    {
        var length = _bytes.Length;
        foreach (var value in _bytes)
        {
            if (!Printable(value))
            {
                length = checked(length + EscapeLength - 1);
            }
        }

        return string.Create(length, _bytes, static (output, bytes) =>
        {
            const string hex = "0123456789ABCDEF";
            const int shift = 4;
            const int mask = 15;
            const int high = 2;
            const int low = 3;
            var offset = 0;
            foreach (var value in bytes)
            {
                if (Printable(value))
                {
                    output[offset] = (char)value;
                    offset++;
                    continue;
                }

                output[offset] = '\\';
                output[offset + 1] = 'x';
                output[offset + high] = hex[value >> shift];
                output[offset + low] = hex[value & mask];
                offset += EscapeLength;
            }
        });
    }

    /// <summary>Converts a SQL value, copying mutable inputs.</summary>
    /// <param name="value">SQL operand.</param>
    /// <returns>The immutable payload or null on conversion failure.</returns>
    internal static Blob? ConvertValue(object value) => value switch
    {
        Blob blob => blob,
        byte[] bytes => new Blob((byte[])bytes.Clone()),
        string text => Parse(text),
        _ => null,
    };

    /// <summary>Identifies bytes with an unambiguous literal form.</summary>
    /// <param name="value">Input byte.</param>
    /// <returns>Whether the byte needs no escape.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool Printable(byte value) => (char)value is >= ' ' and <= '~' and not ('\\' or '\'' or '"');

    /// <summary>Decodes plain ASCII and hexadecimal byte escapes.</summary>
    /// <param name="text">Encoded input.</param>
    /// <returns>The decoded value or null on malformed input.</returns>
    private static Blob? Parse(string text)
    {
        const int digits = 2;
        var bytes = new byte[text.Length];
        var written = 0;
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '\\')
            {
                if (text.Length - i < EscapeLength || text[i + 1] != 'x'
                    || !byte.TryParse(text.AsSpan(i + digits, digits), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out bytes[written]))
                {
                    return null;
                }

                i += EscapeLength - 1;
            }
            else if (char.IsAscii(text[i]))
            {
                bytes[written] = (byte)text[i];
            }
            else
            {
                return null;
            }

            written++;
        }

        Array.Resize(ref bytes, written);
        return new(bytes);
    }
}
