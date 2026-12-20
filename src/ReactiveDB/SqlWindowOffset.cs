// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Checks row-dependent window offsets without rounding fractional values.</summary>
internal static class SqlWindowOffset
{
    /// <summary>Validates an offset evaluated in the current row.</summary>
    /// <param name="value">SQL scalar offset.</param>
    /// <returns>Nonnegative bounded offset.</returns>
    /// <exception cref="FormatException">Offset is null, fractional, negative or oversized.</exception>
    internal static int Read(object? value) => value switch
    {
        byte number => number,
        short number when number >= 0 => number,
        int number when number >= 0 => number,
        long number when number is >= 0 and <= int.MaxValue => (int)number,
        decimal number when number is >= 0 and <= int.MaxValue && decimal.Truncate(number) == number => (int)number,
        _ => throw new FormatException("Window offset must be a nonnegative integral value within Int32 range."),
    };
}
