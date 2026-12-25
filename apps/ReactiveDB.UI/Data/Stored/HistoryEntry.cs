// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Stored;

/// <summary>A script that was run.</summary>
/// <param name="Location">Location of its source.</param>
/// <param name="Source">Name of its source.</param>
/// <param name="Sql">Script as it was written.</param>
/// <param name="Time">Start of the run.</param>
/// <param name="Duration">Time that it needed.</param>
/// <param name="Rows">Received or changed rows.</param>
/// <param name="Failure">Why it ended early, or null when it was completed.</param>
internal sealed record HistoryEntry(string Location, string Source, string Sql, DateTimeOffset Time, TimeSpan Duration, long Rows, string? Failure);
