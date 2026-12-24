// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>String statistics and optional truncated bounds stored in an ORC footer.</summary>
/// <param name="Minimum">Recorded minimum string.</param>
/// <param name="Maximum">Recorded maximum string.</param>
/// <param name="Sum">Recorded sum of string lengths.</param>
/// <param name="LowerBound">Recorded lower bound.</param>
/// <param name="UpperBound">Recorded upper bound.</param>
[System.Diagnostics.DebuggerDisplay("{ToString(),nq}")]
public sealed record OrcStringStatistics(string? Minimum, string? Maximum, long? Sum, string? LowerBound, string? UpperBound);
