// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Charts;

/// <summary>Something about a column that is worth a look.</summary>
/// <param name="Text">Plain sentence.</param>
/// <param name="Action">Rows that explain the hint.</param>
/// <param name="IsProblem">Whether the values may be wrong.</param>
internal sealed record QualityHint(string Text, QualityAction Action = QualityAction.None, bool IsProblem = true)
{
    /// <summary>Share of rows without a value from which it is mentioned.</summary>
    private const double ManyEmpty = 0.2;

    /// <summary>Share of different values from which a column looks like a key.</summary>
    private const double AlmostUnique = 0.95;

    /// <summary>Error of an estimated number of different values.</summary>
    private const double EstimateError = 0.03;

    /// <summary>Distance from the quartiles, as a multiple of their distance, from which a value is unusual.</summary>
    private const double Fence = 3;

    /// <summary>Rows from which different values mean something.</summary>
    private const int FewRows = 20;

    /// <summary>Finds the hints of a column.</summary>
    /// <param name="column">Summary.</param>
    /// <returns>The hints, with the most important one first.</returns>
    internal static List<QualityHint> Find(ColumnSummary column)
    {
        var hints = new List<QualityHint>();
        if (column.Filled == 0)
        {
            return column.Rows == 0 ? hints : [new("Always empty")];
        }

        if (column.Share < 1 - ManyEmpty)
        {
            hints.Add(new($"Empty in {ProfileText.Percent(1 - column.Share)} of the rows", QualityAction.Missing));
        }

        if (column is { Distinct: 1, Rows: > 1 })
        {
            hints.Add(new(column.Empty == 0 ? "The same value in every row" : "Only one value, otherwise empty"));
        }

        AddKey(column, hints);
        AddKind(column, hints);
        return hints;
    }

    /// <summary>Finds the usual range of numbers.</summary>
    /// <param name="column">Summary.</param>
    /// <returns>The range, or null when most values are equal or no quartiles are known.</returns>
    internal static ChartRange? Limits(ColumnSummary column)
    {
        if (column is not { Kind: AxisKind.Number, Quartiles: { } quartiles, Filled: >= FewRows } || quartiles.Upper <= quartiles.Lower)
        {
            return null;
        }

        var distance = (quartiles.Upper - quartiles.Lower) * Fence;
        return new(quartiles.Lower - distance, quartiles.Upper + distance);
    }

    /// <summary>Tells that values do not suit the rest of their column.</summary>
    /// <param name="column">Summary.</param>
    /// <param name="hints">Receives the hints.</param>
    private static void AddKind(ColumnSummary column, List<QualityHint> hints)
    {
        if (column.Likeness is { } kind)
        {
            hints.Add(new(kind is AxisKind.Number ? "Text that contains only numbers" : "Text that contains only dates"));
        }

        if (Limits(column) is { } limits && column.Range is { } range && (range.From < limits.From || range.To > limits.To))
        {
            hints.Add(new($"Values far from the others, such as {(range.To > limits.To ? column.Maximum : column.Minimum)}", QualityAction.Outside));
        }
    }

    /// <summary>Tells whether a column can identify a row.</summary>
    /// <param name="column">Summary.</param>
    /// <param name="hints">Receives the hint.</param>
    private static void AddKey(ColumnSummary column, List<QualityHint> hints)
    {
        if (column is not { Distinct: { } distinct, Filled: >= FewRows } || IsMeasurement(column))
        {
            return;
        }

        QualityHint? hint = (column.IsDistinctEstimate, (double)distinct / column.Filled) switch
        {
            (true, >= 1 - EstimateError) => new("Almost every value is different", QualityAction.Repeated, false),
            (true, _) => null,
            (_, >= 1) when column.IsPart => new($"Every value of the {(column.IsStart ? "first rows" : "sample")} is different", IsProblem: false),
            (_, >= 1) => new(column.Empty == 0 ? "Every value is different, so it can identify a row" : "Every value is different", IsProblem: false),
            (_, >= AlmostUnique) => new($"{StatusText.Count(column.Filled - distinct, "repeated value")} in an almost unique column", QualityAction.Repeated),
            _ => null,
        };
        if (hint is not null)
        {
            hints.Add(hint);
        }
    }

    /// <summary>Determines whether the smallest or the largest number has a fraction.</summary>
    /// <param name="column">Summary.</param>
    /// <returns><see langword="true"/> for measurements, whose different values mean nothing.</returns>
    private static bool IsMeasurement(ColumnSummary column) =>
        column is { Kind: AxisKind.Number, Range: { } range } && !(double.IsInteger(range.From) && double.IsInteger(range.To));
}
