// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Guides;

/// <summary>A calculation with a column and a second value.</summary>
/// <param name="Left">First value.</param>
/// <param name="Kind">Calculation.</param>
/// <param name="Right">Second value, or null for a number.</param>
/// <param name="Number">Second value when it is not a column.</param>
internal sealed record Calculation(QuestionColumn Left, CalculationKind Kind, QuestionColumn? Right, decimal Number = 0);
