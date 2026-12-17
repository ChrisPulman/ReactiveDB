// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>A calendar interval with independent month, day and microsecond components.</summary>
/// <param name="Months">Calendar months.</param>
/// <param name="Days">Calendar days.</param>
/// <param name="Microseconds">Sub-day or extended elapsed microseconds.</param>
[System.Diagnostics.DebuggerDisplay("{Months} months {Days} days {Microseconds} microseconds")]
public readonly record struct Interval(int Months, int Days, long Microseconds) : IComparable<Interval>, IComparable
{
    /// <summary>Days used per month when comparing intervals.</summary>
    private const int DaysPerMonth = 30;

    /// <summary>Microseconds per comparison day.</summary>
    private const long MicrosecondsPerDay = 86_400_000_000;

    /// <summary>Gets the comparison magnitude without losing the stored calendar components.</summary>
    internal Int128 Magnitude => ((((Int128)Months * DaysPerMonth) + Days) * MicrosecondsPerDay) + Microseconds;

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public int CompareTo(Interval other) => Magnitude.CompareTo(other.Magnitude);

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">The operand is not an interval.</exception>
    public int CompareTo(object? obj) => obj switch { null => 1, Interval other => CompareTo(other), _ => throw new ArgumentException("Expected an interval.", nameof(obj)) };

    /// <inheritdoc/>
    public bool Equals(Interval other) => Magnitude == other.Magnitude;

    /// <inheritdoc/>
    public override int GetHashCode() => Magnitude.GetHashCode();

    /// <inheritdoc/>
    public override string ToString() => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{Months} months {Days} days {Microseconds} microseconds");
}
