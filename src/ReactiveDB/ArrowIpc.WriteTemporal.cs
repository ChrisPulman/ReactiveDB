// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Arrow IPC temporal writing.</summary>
public static partial class ArrowIpc
{
    /// <summary>Encodes an unspecified timestamp relative to the Unix epoch.</summary>
    /// <param name="value">Timestamp value.</param>
    /// <returns>Exact microseconds since the epoch.</returns>
    /// <exception cref="ArgumentException">The timestamp has a timezone or sub-microsecond precision.</exception>
    private static long WriteTimestamp(DateTime value)
    {
        if (value.Kind != DateTimeKind.Unspecified)
        {
            throw new ArgumentException("Timestamp values must have DateTimeKind.Unspecified.", nameof(value));
        }

        return WriteMicroseconds(value.Ticks - DateTime.UnixEpoch.Ticks);
    }

    /// <summary>Converts ticks to exact microseconds.</summary>
    /// <param name="ticks">Tick count.</param>
    /// <returns>Microsecond count.</returns>
    /// <exception cref="ArgumentException">The value has sub-microsecond precision.</exception>
    private static long WriteMicroseconds(long ticks)
    {
        if (ticks % TimeSpan.TicksPerMicrosecond != 0)
        {
            throw new ArgumentException("Temporal values must have exact microsecond precision.", nameof(ticks));
        }

        return ticks / TimeSpan.TicksPerMicrosecond;
    }
}
