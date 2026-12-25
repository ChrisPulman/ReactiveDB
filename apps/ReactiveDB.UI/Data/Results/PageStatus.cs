// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Results;

/// <summary>What is known about a paged relation.</summary>
/// <param name="Rows">Number of rows known so far.</param>
/// <param name="IsExact">Whether <paramref name="Rows"/> is exact instead of an estimate or a lower limit.</param>
/// <param name="IsLoading">Whether visible rows are on their way.</param>
/// <param name="Error">Why loading stopped, or null. Loading continues after a retry.</param>
internal sealed record PageStatus(long Rows, bool IsExact, bool IsLoading, Exception? Error);
