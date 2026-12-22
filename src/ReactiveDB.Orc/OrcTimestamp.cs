// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.
using System.Diagnostics;

namespace ReactiveDB;

/// <summary>An exact ORC timestamp without host timezone conversion.</summary>
/// <param name="SecondsSince2015">Encoded whole seconds since the ORC 2015 epoch.</param>
/// <param name="Nanoseconds">Fractional nanoseconds within the second.</param>
/// <param name="IsInstant">Whether the value is an instant.</param>
/// <param name="WriterTimeZone">Writer timezone for local timestamps, or null for instants.</param>
[DebuggerDisplay("{ToString(),nq}")]
public readonly record struct OrcTimestamp(long SecondsSince2015, int Nanoseconds, bool IsInstant, string? WriterTimeZone);
