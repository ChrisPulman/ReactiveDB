// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Text;

namespace ReactiveDB.UI.Data;

/// <summary>Reads the places in a tree that SQL Server stores as hierarchyid. The library of Microsoft that does it needs Windows.</summary>
internal static class SqlServerPath
{
    /// <summary>Bits of a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>Spellings of a number and the smallest number of each. An x is a bit of the distance to it, and T is 1 in the last number of a level.</summary>
    private static readonly (string Bits, long Start)[] Spellings =
    [
        ("01xxT", 0),
        ("100xxT", 4),
        ("101xxxT", 8),
        ("110xx0x1xxxT", 16),
        ("1110xxx0xxx0x1xxxT", 80),
        ("11110xxxxx0xxx0x1xxxT", 1104),
        ("111110xxxxxxxxxxxxxxxxxxx0xxxxxx0xxx0x1xxxT", 5200),
        ("111111xxxxxxxxxxxxxx0xxxxxxxxxxxxxxxxxxxxx0xxxxxx0xxx0x1xxxT", 4_294_972_496),
        ("00111xxxT", -8),
        ("0010xx0x1xxxT", -72),
        ("000110xxxxx0xxx0x1xxxT", -4168),
        ("000101xxxxxxxxxxxxxxxxxxx0xxxxxx0xxx0x1xxxT", -4_294_971_464),
        ("000100xxxxxxxxxxxxxx0xxxxxxxxxxxxxxxxxxxxx0xxxxxx0xxx0x1xxxT", -281_479_271_682_120),
    ];

    /// <summary>Writes a place.</summary>
    /// <param name="data">Stored bytes.</param>
    /// <returns>Text such as /1/3.5/, or null when the bytes are not a place.</returns>
    internal static string? Format(ReadOnlySpan<byte> data)
    {
        var result = new StringBuilder("/");
        var position = 0;
        while (Find(data, position) is { } spelling)
        {
            var (value, isLast) = Read(data, ref position, spelling);
            _ = result.Append(CultureInfo.InvariantCulture, $"{(isLast ? value : value - 1)}{(isLast ? '/' : '.')}");
        }

        return result[^1] is '/' && (data.Length * ByteBits) - position < ByteBits ? result.ToString() : null;
    }

    /// <summary>Finds the spelling of the next number.</summary>
    /// <param name="data">Stored bytes.</param>
    /// <param name="position">First bit of the number.</param>
    /// <returns>The spelling, or null at the end.</returns>
    private static (string Bits, long Start)? Find(ReadOnlySpan<byte> data, int position)
    {
        foreach (var spelling in Spellings)
        {
            var index = 0;
            while (spelling.Bits[index] is not 'x' && Bit(data, position + index) == spelling.Bits[index] - '0')
            {
                index++;
            }

            if (spelling.Bits[index] is 'x' && position + spelling.Bits.Length <= data.Length * ByteBits)
            {
                return spelling;
            }
        }

        return null;
    }

    /// <summary>Reads a number.</summary>
    /// <param name="data">Stored bytes.</param>
    /// <param name="position">First bit of the number, which moves behind it.</param>
    /// <param name="spelling">Spelling of the number.</param>
    /// <returns>The number, and whether its level ends.</returns>
    private static (long Value, bool IsLast) Read(ReadOnlySpan<byte> data, ref int position, (string Bits, long Start) spelling)
    {
        var distance = 0L;
        foreach (var kind in spelling.Bits)
        {
            distance = kind is 'x' ? (distance << 1) | (uint)Bit(data, position) : distance;
            position++;
        }

        return (spelling.Start + distance, Bit(data, position - 1) == 1);
    }

    /// <summary>Reads a bit.</summary>
    /// <param name="data">Stored bytes.</param>
    /// <param name="position">Position of the bit.</param>
    /// <returns>The bit, or zero behind the end.</returns>
    private static int Bit(ReadOnlySpan<byte> data, int position)
    {
        var index = position / ByteBits;
        return index < data.Length ? (data[index] >> (ByteBits - 1 - (position % ByteBits))) & 1 : 0;
    }
}
