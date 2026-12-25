// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Schema;

/// <summary>A condition on one column.</summary>
/// <param name="Column">Column.</param>
/// <param name="Operator">Comparison.</param>
/// <param name="Values">Typed values: none, one, two for a range, or several for a list. A value of <see cref="FilterOperator.IsEmpty"/> also counts as empty.</param>
internal sealed record ColumnFilter(ColumnModel Column, FilterOperator Operator, IReadOnlyList<object?> Values);
