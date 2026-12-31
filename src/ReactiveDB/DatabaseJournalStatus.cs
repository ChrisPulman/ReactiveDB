// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Describes the commits that the next open replays because no checkpoint contains them.</summary>
/// <param name="Segments">Number of journal segments. Each commit after the first writes one.</param>
/// <param name="Bytes">Total file size of these segments.</param>
[System.Diagnostics.DebuggerDisplay("Segments = {Segments}, Bytes = {Bytes}")]
public readonly record struct DatabaseJournalStatus(int Segments, long Bytes);
