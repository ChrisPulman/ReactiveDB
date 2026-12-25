// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Schema;

namespace ReactiveDB.UI.Data.Guides;

/// <summary>A condition on a column or on a value of the answer.</summary>
/// <param name="Operator">Comparison.</param>
/// <param name="Values">Values as text without regional formats: none, one, two for a range, or several for a list.</param>
internal sealed record QuestionFilter(FilterOperator Operator, IReadOnlyList<string> Values)
{
    /// <summary>Gets the column, or null when <see cref="Label"/> names a value of the answer.</summary>
    public QuestionColumn? Column { get; init; }

    /// <summary>Gets the name of a total or calculation of the answer, or null.</summary>
    public string? Label { get; init; }
}
