// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Raw timestamp bounds and submillisecond fields stored in an ORC footer.</summary>
/// <param name="Minimum">Recorded minimum timestamp.</param>
/// <param name="Maximum">Recorded maximum timestamp.</param>
/// <param name="MinimumUtc">Recorded minimum UTC timestamp.</param>
/// <param name="MaximumUtc">Recorded maximum UTC timestamp.</param>
/// <param name="MinimumNanos">Recorded minimum nanosecond field.</param>
/// <param name="MaximumNanos">Recorded maximum nanosecond field.</param>
[System.Diagnostics.DebuggerDisplay("{ToString(),nq}")]
public sealed record OrcTimestampStatistics(long? Minimum, long? Maximum, long? MinimumUtc, long? MaximumUtc, uint? MinimumNanos, uint? MaximumNanos);
