// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Editing;

/// <summary>A row that differs between two relations.</summary>
/// <param name="Kind">Kind of difference.</param>
/// <param name="Left">Values of the left relation, or null for an added row.</param>
/// <param name="Right">Values of the right relation, or null for a removed row.</param>
/// <param name="Columns">Columns of a changed row with different values, as positions in <see cref="RowComparer.Columns"/>.</param>
internal sealed record RowDifference(DifferenceKind Kind, object?[]? Left, object?[]? Right, IReadOnlyList<int> Columns);
