// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>A pair of logical row indices produced by an inner equijoin.</summary>
/// <param name="BuildRow">Logical build row, including repeated selections.</param>
/// <param name="ProbeRow">Logical probe row, including repeated selections.</param>
internal readonly record struct VectorJoinMatch(int BuildRow, int ProbeRow);
