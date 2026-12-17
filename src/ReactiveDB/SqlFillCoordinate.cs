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
        _ => Convert.ToDecimal(value, CultureInfo.InvariantCulture),
    };
}
