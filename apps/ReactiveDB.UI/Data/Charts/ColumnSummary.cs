// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Charts;

/// <summary>What is known about the values of one column.</summary>
/// <param name="Name">Column name.</param>
/// <param name="Type">Data type, or empty when it is not known.</param>
/// <param name="Rows">Number of rows.</param>
internal sealed record ColumnSummary(string Name, string Type, long Rows)
{
    /// <summary>Gets the number of rows that the distribution, the quartiles and the frequent values come from.</summary>
    internal long Sampled { get; init; }

    /// <summary>Gets the kind of the values.</summary>
    internal AxisKind Kind { get; init; }

    /// <summary>Gets the number of rows with a value.</summary>
    internal long Filled { get; init; }

    /// <summary>Gets the number of different values, or null when it is not known.</summary>
    internal long? Distinct { get; init; }

    /// <summary>Gets a value indicating whether <see cref="Distinct"/> is an estimate.</summary>
    internal bool IsDistinctEstimate { get; init; }

    /// <summary>Gets the smallest value.</summary>
    internal string? Minimum { get; init; }

    /// <summary>Gets the largest value.</summary>
    internal string? Maximum { get; init; }

    /// <summary>Gets the average of numbers.</summary>
    internal double? Average { get; init; }

    /// <summary>Gets the values that divide the rows into four equal parts, as numbers or seconds since 1970.</summary>
    internal (double Lower, double Median, double Upper)? Quartiles { get; init; }

    /// <summary>Gets a value indicating whether <see cref="Quartiles"/> come from a part of the rows.</summary>
    internal bool IsQuartileEstimate { get; init; }

    /// <summary>Gets the covered numbers, or seconds since 1970.</summary>
    internal ChartRange? Range { get; init; }

    /// <summary>Gets the most frequent values.</summary>
    internal ValueCount[] Top { get; init; } = [];

    /// <summary>Gets a value indicating whether the counts of <see cref="Top"/> are lower limits.</summary>
    internal bool IsTopEstimate { get; init; }

    /// <summary>Gets the distribution of numbers and dates, or null.</summary>
    internal ChartModel? Histogram { get; init; }

    /// <summary>Gets the kind that every text looks like, or null when the text is only text.</summary>
    internal AxisKind? Likeness { get; init; }

    /// <summary>Gets a value indicating whether the source has more rows than <see cref="Rows"/>.</summary>
    internal bool IsPart { get; init; }

    /// <summary>Gets a value indicating whether a part of the rows is the start of the table and not an even sample.</summary>
    internal bool IsStart { get; init; }

    /// <summary>Gets a value indicating whether the distribution and the frequent values come from a part of the rows.</summary>
    internal bool IsSampled => Sampled < Rows || IsPart;

    /// <summary>Gets the number of rows without a value.</summary>
    internal long Empty => Rows - Filled;

    /// <summary>Gets the share of rows with a value.</summary>
    internal double Share => Rows == 0 ? 0 : (double)Filled / Rows;

    /// <summary>Keeps exact numbers that the source calculated earlier where reading the values gave only an estimate.</summary>
    /// <param name="earlier">Earlier summary of the same column.</param>
    /// <returns>The summary with the most exact numbers.</returns>
    internal ColumnSummary Refine(ColumnSummary earlier)
    {
        // The numbers of a part of the rows, or of rows that changed since, do not describe this summary.
        if (earlier.IsPart || earlier.Rows != Rows || earlier.Filled != Filled)
        {
            return this;
        }

        var result = this;
        if (IsDistinctEstimate && earlier is { Distinct: not null, IsDistinctEstimate: false })
        {
            result = result with { Distinct = earlier.Distinct, IsDistinctEstimate = false };
        }

        return IsQuartileEstimate && earlier is { Quartiles: not null, IsQuartileEstimate: false }
            ? result with { Quartiles = earlier.Quartiles, IsQuartileEstimate = false }
            : result;
    }

    /// <summary>Writes a quartile.</summary>
    /// <param name="value">Number, or seconds since 1970.</param>
    /// <returns>Display text.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal string Text(double value) => Kind is AxisKind.Time ? ChartValue.Name(ChartValue.Time(value)) : ChartTicks.Text(new(Kind, Name, 0, 1), value);
}
