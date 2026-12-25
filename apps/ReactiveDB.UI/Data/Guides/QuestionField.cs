// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Guides;

/// <summary>A column of the answer: a column, a calculation or a formula, on its own or as a total.</summary>
/// <param name="Label">Name in the answer.</param>
internal sealed record QuestionField(string Label)
{
    /// <summary>Gets the column, or null for a calculation, a formula or a number of rows.</summary>
    public QuestionColumn? Column { get; init; }

    /// <summary>Gets the calculation, or null.</summary>
    public Calculation? Calculation { get; init; }

    /// <summary>Gets a SQL expression written by the user, or null.</summary>
    public string? Formula { get; init; }

    /// <summary>Gets the total of each group.</summary>
    public TotalKind Total { get; init; }

    /// <summary>Gets the period of a date.</summary>
    public DatePeriod Period { get; init; }

    /// <summary>Lists the columns that the value needs. Those of a formula are unknown.</summary>
    /// <returns>Columns, or an empty list.</returns>
    internal IReadOnlyList<QuestionColumn> Uses() => this switch
    {
        { Column: { } column } => [column],
        { Calculation: { Right: { } right } both } => [both.Left, right],
        { Calculation: { } single } => [single.Left],
        _ => [],
    };
}
