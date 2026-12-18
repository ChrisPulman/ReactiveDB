// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Reports one committed ingestion chunk.</summary>
/// <param name="ChunkNumber">One-based committed chunk number.</param>
/// <param name="Count">Rows committed in this chunk.</param>
/// <param name="Total">Total rows committed by this enumeration.</param>
[System.Diagnostics.DebuggerDisplay("Chunk = {ChunkNumber}, Count = {Count}, Total = {Total}")]
public sealed record IngestionProgress(long ChunkNumber, int Count, long Total);
