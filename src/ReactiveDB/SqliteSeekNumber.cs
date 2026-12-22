// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Compares SQLite integer and real values without rounding the integer.</summary>
internal static class SqliteSeekNumber
{
    /// <summary>Gets the exclusive upper bound for a signed 64-bit integer.</summary>
    private const double IntegerUpperBound = 9223372036854775808.0;

    /// <summary>Compares an integer with a non-NaN real, returning their ordering sign.</summary>
    /// <param name="integer">The integer operand.</param>
    /// <param name="real">The real operand; the caller excludes NaN.</param>
    /// <returns>A negative value, zero, or a positive value according to the ordering.</returns>
    internal static int Compare(long integer, double real)
    {
        if (real >= IntegerUpperBound)
        {
            return -1;
        }

        if (real < -IntegerUpperBound)
        {
            return 1;
        }

        var truncated = (long)real;
        var comparison = integer.CompareTo(truncated);
        return comparison != 0 ? comparison : ((double)truncated).CompareTo(real);
    }
}
