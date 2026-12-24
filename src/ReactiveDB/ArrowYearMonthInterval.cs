// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace ReactiveDB;

/// <summary>An Arrow year-month interval with an exact signed month component.</summary>
/// <param name="Months">The signed number of months, without normalization.</param>
[DebuggerDisplay("Months = {Months}")]
public readonly record struct ArrowYearMonthInterval(int Months);
