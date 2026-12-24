// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Range and sum statistics stored for an ORC column.</summary>
/// <typeparam name="T">Stored value type, including nullability.</typeparam>
/// <param name="Minimum">Recorded minimum.</param>
/// <param name="Maximum">Recorded maximum.</param>
/// <param name="Sum">Recorded sum.</param>
[System.Diagnostics.DebuggerDisplay("{ToString(),nq}")]
public sealed record OrcRangeStatistics<T>(T Minimum, T Maximum, T Sum);
