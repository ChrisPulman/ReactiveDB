// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Metrics of one completed EXPLAIN ANALYZE execution.</summary>
/// <param name="Rows">Rows that the statement returned.</param>
/// <param name="Milliseconds">Elapsed wall time.</param>
/// <param name="PeakBytes">Peak bytes charged to the query budget, or null without a finite budget.</param>
/// <param name="SpillBytes">Bytes written to temporary files, or null without a finite budget.</param>
internal readonly record struct SqlExplainMetrics(long Rows, double Milliseconds, long? PeakBytes, long? SpillBytes);
