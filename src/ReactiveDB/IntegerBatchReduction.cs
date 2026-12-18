// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Exact integer batch statistics.</summary>
/// <param name="Sum">Exact wide sum, including zero for empty input.</param>
/// <param name="Count">Number of elements.</param>
/// <param name="Minimum">Smallest value or null for empty input.</param>
/// <param name="Maximum">Largest value or null for empty input.</param>
[System.Diagnostics.DebuggerDisplay("Count = {Count}, Sum = {Sum}")]
public readonly record struct IntegerBatchReduction(Int128 Sum, long Count, int? Minimum, int? Maximum);
