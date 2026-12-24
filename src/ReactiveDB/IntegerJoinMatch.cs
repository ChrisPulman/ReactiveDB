// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>
/// A pair of logical row offsets produced by an integer join. Offsets are zero-based
/// across all batches on each side after selection, including rows with null values.
/// An unmatched side is null; semi and anti joins emit only the left row once.
/// </summary>
/// <param name="LeftRow">The left row offset, or null when the left side is unmatched.</param>
/// <param name="RightRow">The right row offset, or null when the right side is unmatched or omitted.</param>
[System.Diagnostics.DebuggerDisplay("Left = {LeftRow}, Right = {RightRow}")]
public readonly record struct IntegerJoinMatch(long? LeftRow, long? RightRow);
