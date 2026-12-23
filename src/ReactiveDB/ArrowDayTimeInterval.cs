// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace ReactiveDB;

/// <summary>An Arrow day-time interval preserving its independent signed components.</summary>
/// <param name="Days">The signed day component, without normalization.</param>
/// <param name="Milliseconds">The signed millisecond component, without normalization.</param>
[DebuggerDisplay("Days = {Days}, Milliseconds = {Milliseconds}")]
public readonly record struct ArrowDayTimeInterval(int Days, int Milliseconds);
