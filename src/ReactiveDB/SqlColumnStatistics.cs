// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Exact null and distinct counts for one analyzed column.</summary>
/// <param name="Nulls">Rows whose value is NULL.</param>
/// <param name="Distinct">Distinct non-null values under SQL grouping equality.</param>
internal readonly record struct SqlColumnStatistics(long Nulls, long Distinct);
