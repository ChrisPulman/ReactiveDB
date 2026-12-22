// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Interpolates fixed offset clocks on the UTC microsecond axis.</summary>
internal static class SqlFillOffset
{
    /// <summary>Microseconds per offset second.</summary>
    private const long MicrosPerSecond = 1_000_000;

    /// <summary>Gets the unwrapped UTC microsecond coordinate.</summary>
    /// <param name="value">The clock.</param>
    /// <returns>The UTC microseconds.</returns>
    internal static decimal Coordinate(TimeWithOffset value) => checked(value.LocalMicroseconds - ((long)value.OffsetSeconds * MicrosPerSecond));

    /// <summary>Interpolates clocks while retaining the left offset.</summary>
    /// <param name="a">The left clock.</param>
    /// <param name="b">The right clock.</param>
    /// <param name="x">The target coordinate.</param>
    /// <param name="left">The left coordinate.</param>
    /// <param name="right">The right coordinate.</param>
    /// <returns>The interpolated clock.</returns>
    internal static TimeWithOffset Interpolate(TimeWithOffset a, TimeWithOffset b, decimal x, decimal left, decimal right)
    {
        var utc = SqlFillWide.Interpolate(new(Coordinate(a)), new(Coordinate(b)), x, left, right);
        var local = checked((long)(utc + ((long)a.OffsetSeconds * MicrosPerSecond)));
        return new(local, a.OffsetSeconds);
    }
}
