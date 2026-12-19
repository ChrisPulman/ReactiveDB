// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Numerics;

namespace ReactiveDB;

/// <summary>Creates validated column vectors.</summary>
internal static class VectorColumns
{
    /// <summary>Number of validity bits per word.</summary>
    internal const int BitsPerWord = 64;

    /// <summary>Creates a column with one stored value per row.</summary>
    /// <typeparam name="T">Element type.</typeparam>
    /// <param name="values">Borrowed physical values.</param>
    /// <param name="validity">Optional per-row bitset; set bits identify non-null rows.</param>
    /// <returns>The flat column.</returns>
    /// <exception cref="ArgumentException">The validity bitset is too short.</exception>
    internal static VectorColumn<T> Flat<T>(ReadOnlyMemory<T> values, ReadOnlyMemory<ulong>? validity)
        where T : unmanaged, INumber<T>
    {
        CheckValidity(values.Length, validity);
        return new(VectorEncoding.Flat, values, ReadOnlyMemory<int>.Empty, validity, values.Length, T.Zero, T.Zero, false);
    }

    /// <summary>Creates a column that repeats one value or one null.</summary>
    /// <typeparam name="T">Element type.</typeparam>
    /// <param name="value">Repeated value, ignored for a null constant.</param>
    /// <param name="isNull">Whether every row is null.</param>
    /// <param name="length">Number of physical rows.</param>
    /// <returns>The constant column.</returns>
    internal static VectorColumn<T> Constant<T>(T value, bool isNull, int length)
        where T : unmanaged, INumber<T>
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        return new(VectorEncoding.Constant, ReadOnlyMemory<T>.Empty, ReadOnlyMemory<int>.Empty, null, length, value, T.Zero, isNull);
    }

    /// <summary>Creates a column whose rows reference shared entries.</summary>
    /// <typeparam name="T">Element type.</typeparam>
    /// <param name="entries">Borrowed dictionary entries.</param>
    /// <param name="codes">Borrowed per-row entry indices; codes of null rows are ignored.</param>
    /// <param name="validity">Optional per-row bitset; set bits identify non-null rows.</param>
    /// <returns>The dictionary column.</returns>
    /// <exception cref="ArgumentException">The validity bitset is too short.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A non-null row references a missing entry.</exception>
    internal static VectorColumn<T> Dictionary<T>(ReadOnlyMemory<T> entries, ReadOnlyMemory<int> codes, ReadOnlyMemory<ulong>? validity)
        where T : unmanaged, INumber<T>
    {
        CheckValidity(codes.Length, validity);
        var column = new VectorColumn<T>(VectorEncoding.Dictionary, entries, codes, validity, codes.Length, T.Zero, T.Zero, false);
        var span = codes.Span;
        for (var row = 0; row < span.Length; row++)
        {
            if (!column.IsValid(row))
            {
                continue;
            }

            ArgumentOutOfRangeException.ThrowIfNegative(span[row], nameof(codes));
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(span[row], entries.Length, nameof(codes));
        }

        return column;
    }

    /// <summary>Creates a non-null arithmetic progression.</summary>
    /// <param name="start">First term.</param>
    /// <param name="step">Difference between adjacent terms.</param>
    /// <param name="length">Number of physical rows.</param>
    /// <returns>The sequence column.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The length is negative or the last term overflows.</exception>
    internal static VectorColumn<long> Sequence(long start, long step, int length)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);
        var last = start + ((Int128)step * Math.Max(0, length - 1));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(last, long.MaxValue, nameof(step));
        ArgumentOutOfRangeException.ThrowIfLessThan(last, long.MinValue, nameof(step));
        return new(VectorEncoding.Sequence, ReadOnlyMemory<long>.Empty, ReadOnlyMemory<int>.Empty, null, length, start, step, false);
    }

    /// <summary>Validates that a bitset covers every row.</summary>
    /// <param name="length">Physical row count.</param>
    /// <param name="validity">Optional bitset.</param>
    /// <exception cref="ArgumentException">The bitset is too short.</exception>
    private static void CheckValidity(int length, ReadOnlyMemory<ulong>? validity)
    {
        if (validity is { } mask && mask.Length < ((long)length + BitsPerWord - 1) / BitsPerWord)
        {
            throw new ArgumentException("The validity mask must cover every physical row.", nameof(validity));
        }
    }
}
