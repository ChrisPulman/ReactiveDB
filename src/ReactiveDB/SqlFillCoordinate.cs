// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB;

/// <summary>Arithmetic interpolation coordinates.</summary>
internal static class SqlFillCoordinate
{
    /// <summary>Preserves integral precision and temporal coordinate differences.</summary>
    /// <param name="value">Coordinate.</param>
    /// <returns>Arithmetic coordinate.</returns>
    internal static decimal Read(object value) => value switch
    {
        DateTime date => date.Ticks,
        DateTimeOffset date => date.UtcTicks,
        DateOnly date => date.DayNumber,
        TimeOnly time => time.Ticks,
        TimeSpan duration => duration.Ticks,
        NanosecondTimestamp nano => (decimal)nano.NanosecondsSinceUnixEpoch,
        Interval interval => SqlFillInterval.Coordinate(interval),
        TimeWithOffset clock => SqlFillOffset.Coordinate(clock),
        Int128 signed => (decimal)signed,
        UInt128 unsigned => (decimal)unsigned,
        System.Numerics.BigInteger integer => (decimal)integer,
        ExactDecimal number => number.ToDecimal(),
        _ => Convert.ToDecimal(value, CultureInfo.InvariantCulture),
    };
}
