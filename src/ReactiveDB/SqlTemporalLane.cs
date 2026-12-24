// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Encodes exact DATE and TIMESTAMP values in signed integer lanes.</summary>
internal static class SqlTemporalLane
{
    /// <summary>Encodes a stored temporal scalar using its logical unit.</summary>
    /// <param name="value">Stored date or timestamp.</param>
    /// <returns>Epoch days or microseconds, including infinity markers.</returns>
    /// <exception cref="InvalidOperationException">The scalar is not a supported temporal value.</exception>
    internal static long Encode(object value) => value switch
    {
        DateOnly date => date.DayNumber - SqlExtendedTemporal.UnixDayNumber,
        DateTime timestamp => (timestamp.Ticks / TimeSpan.TicksPerMicrosecond) - (DateTime.UnixEpoch.Ticks / TimeSpan.TicksPerMicrosecond),
        SqlExtendedTemporal temporal => temporal.Count,
        _ => throw new InvalidOperationException("Unsupported vectorized temporal value."),
    };

    /// <summary>Restores a scalar from a temporal lane without losing extended values.</summary>
    /// <param name="value">Epoch count or infinity marker.</param>
    /// <param name="kind">Logical lane kind.</param>
    /// <returns>CLR or extended temporal scalar.</returns>
    /// <exception cref="InvalidOperationException">The lane is not temporal.</exception>
    internal static object Decode(long value, SqlVectorizedKind kind)
    {
        var unit = kind switch
        {
            SqlVectorizedKind.Date => SqlTemporalUnit.Date,
            SqlVectorizedKind.Timestamp => SqlTemporalUnit.Microsecond,
            _ => throw new InvalidOperationException("Unsupported vectorized temporal kind."),
        };
        if (value is long.MinValue or long.MaxValue)
        {
            return new SqlExtendedTemporal(value, unit);
        }

        return unit == SqlTemporalUnit.Date ? SqlExtendedTemporal.Date(value) : SqlExtendedTemporal.FromCount(value, unit);
    }

    /// <summary>Recognizes lane kinds with temporal scalar boxing.</summary>
    /// <param name="kind">Logical lane kind.</param>
    /// <returns>Whether the lane contains a date or timestamp.</returns>
    internal static bool IsTemporal(SqlVectorizedKind kind) => kind is SqlVectorizedKind.Date or SqlVectorizedKind.Timestamp;
}
