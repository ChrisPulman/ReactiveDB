// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Charts.Plans;

namespace ReactiveDB.UI.Views.Charts;

/// <summary>A visible step of a plan.</summary>
/// <param name="Node">Description and numbers.</param>
/// <param name="Depth">Number of steps above it.</param>
/// <param name="Total">Measured time of the query, or null.</param>
internal sealed record PlanLine(PlanNode Node, int Depth, double? Total);
