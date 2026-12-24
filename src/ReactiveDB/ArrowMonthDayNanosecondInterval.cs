// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace ReactiveDB;

/// <summary>An Arrow month-day-nanosecond interval preserving its independent signed components.</summary>
/// <param name="Months">The signed month component, without normalization.</param>
/// <param name="Days">The signed day component, without normalization.</param>
/// <param name="Nanoseconds">The signed nanosecond component, without normalization.</param>
[DebuggerDisplay("Months = {Months}, Days = {Days}, Nanoseconds = {Nanoseconds}")]
public readonly record struct ArrowMonthDayNanosecondInterval(int Months, int Days, long Nanoseconds);
