// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB;

/// <summary>Counts the set bits in an integer's fixed-width representation.</summary>
internal static class SqlBitCount
{
    /// <summary>Counts set bits without sign extension.</summary>
    /// <param name="value">Non-null integer.</param>
    /// <returns>A signed byte containing the population count.</returns>
    /// <exception cref="FormatException">The input is not an integer.</exception>
    internal static object Count(object value) => value is BitString bits ? (long)bits.CountOnes() : value is Int128 wide ? (object)(short)Int128.PopCount(wide) : CountNarrow(value);

    /// <summary>Counts supported narrow integer widths.</summary>
    /// <param name="value">Integer.</param>
    /// <returns>Population count.</returns>
    /// <exception cref="FormatException">Not an integer.</exception>
    private static sbyte CountNarrow(object value) => (sbyte)(value switch
    {
        sbyte number => BitOperations.PopCount(unchecked((byte)number)),
        byte number => BitOperations.PopCount((uint)number),
        short number => BitOperations.PopCount(unchecked((ushort)number)),
        ushort number => BitOperations.PopCount((uint)number),
        int number => BitOperations.PopCount(unchecked((uint)number)),
        uint number => BitOperations.PopCount(number),
        long number => BitOperations.PopCount(unchecked((ulong)number)),
        ulong number => BitOperations.PopCount(number),
        _ => throw new FormatException("BIT_COUNT requires an integer."),
    });
}
