// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Logical temporal type and epoch unit.</summary>
internal enum SqlTemporalUnit
{
    /// <summary>Unix epoch days.</summary>
    Date = 0,

    /// <summary>Unzoned seconds.</summary>
    Second = 1,

    /// <summary>Unzoned milliseconds.</summary>
    Millisecond = 2,

    /// <summary>Unzoned microseconds.</summary>
    Microsecond = 3,

    /// <summary>Unzoned nanoseconds.</summary>
    Nanosecond = 4,

    /// <summary>Absolute microseconds.</summary>
    Instant = 5,
}
