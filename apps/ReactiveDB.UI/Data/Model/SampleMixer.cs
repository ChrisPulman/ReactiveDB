// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Model;

/// <summary>Makes numbers that look random and are the same for the same selection, column and row.</summary>
/// <param name="Selection">Selection of values, so that the user can ask for others.</param>
/// <param name="Column">Column, or a shared number for columns that belong together.</param>
internal readonly record struct SampleMixer(int Selection, int Column)
{
    /// <summary>Odd number that spreads following rows over the whole range.</summary>
    private const ulong Step = 0x9E3779B97F4A7C15;

    /// <summary>First multiplier of the mix.</summary>
    private const ulong First = 0xBF58476D1CE4E5B9;

    /// <summary>Second multiplier of the mix.</summary>
    private const ulong Second = 0x94D049BB133111EB;

    /// <summary>Bits of half a number.</summary>
    private const int Half = 32;

    /// <summary>Mixes the bits of a row number.</summary>
    /// <param name="row">Row number.</param>
    /// <param name="part">Number of the value inside the row.</param>
    /// <returns>A number with evenly spread bits.</returns>
    internal ulong Next(long row, int part = 0)
    {
        const int firstShift = 30;
        const int secondShift = 27;
        const int lastShift = 31;
        const int partShift = 52;
        var value = unchecked((((ulong)(uint)Selection << Half) | (uint)Column) * First) ^ unchecked(((ulong)row + ((ulong)(uint)part << partShift) + 1) * Step);
        value = unchecked((value ^ (value >> firstShift)) * First);
        value = unchecked((value ^ (value >> secondShift)) * Second);
        return value ^ (value >> lastShift);
    }

    /// <summary>Selects one of several values.</summary>
    /// <param name="row">Row number.</param>
    /// <param name="count">Number of values, at least one.</param>
    /// <param name="part">Number of the value inside the row.</param>
    /// <returns>A position from zero.</returns>
    internal long Pick(long row, long count, int part = 0) => (long)(Next(row, part) % (ulong)count);

    /// <summary>Plans a walk through a list that reaches every position once before it starts again.</summary>
    /// <param name="count">Number of positions, at least one.</param>
    /// <returns>First position and distance between two positions.</returns>
    internal (long First, long Step) Walk(int count)
    {
        var step = Pick(0, count) + 1;
        while (System.Numerics.BigInteger.GreatestCommonDivisor(step, count) > 1)
        {
            step++;
        }

        return (Pick(0, count, 1), step);
    }

    /// <summary>Selects a fraction.</summary>
    /// <param name="row">Row number.</param>
    /// <returns>A number from zero to one.</returns>
    internal double Fraction(long row) => Next(row) / (double)ulong.MaxValue;
}
