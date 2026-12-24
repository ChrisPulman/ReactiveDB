// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Calendar used to interpret ORC date and timestamp values.</summary>
public enum OrcCalendar
{
    /// <summary>The calendar is unspecified or unknown.</summary>
    Unknown = 0,

    /// <summary>The Julian calendar transitions to the Gregorian calendar.</summary>
    JulianGregorian = 1,

    /// <summary>The Gregorian calendar applies throughout the supported range.</summary>
    ProlepticGregorian = 2,
}
