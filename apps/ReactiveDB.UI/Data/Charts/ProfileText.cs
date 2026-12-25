// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Charts;

/// <summary>Describes the summary of a column in plain words.</summary>
internal static class ProfileText
{
    /// <summary>Longest value inside a sentence.</summary>
    private const int ValueLength = 24;

    /// <summary>Longest number with all of its digits inside a sentence.</summary>
    private const int NumberLength = 10;

    /// <summary>Share above which rounding would hide that some rows are empty.</summary>
    private const double AlmostAll = 0.995;

    /// <summary>Writes a share.</summary>
    /// <param name="share">Part of one.</param>
    /// <returns>A percentage that says 0% and 100% only when they are exact.</returns>
    internal static string Percent(double share) => share switch
    {
        <= 0 => "0%",
        >= 1 => "100%",
        < 1 - AlmostAll => "<1%",
        > AlmostAll => ">99%",
        _ => $"{share:0%}",
    };

    /// <summary>Names every row of a table or result.</summary>
    /// <param name="rows">Number of rows.</param>
    /// <returns>Text such as "All 20 rows".</returns>
    internal static string All(long rows) => rows switch
    {
        0 => "No rows",
        1 => StatusText.Rows(rows),
        _ => $"All {StatusText.Rows(rows)}",
    };

    /// <summary>Writes the number of different values.</summary>
    /// <param name="column">Summary.</param>
    /// <returns>A number, with "about" before an estimate.</returns>
    internal static string Distinct(ColumnSummary column) => column.Distinct switch
    {
        null => "Not known",
        { } count when column.IsDistinctEstimate => $"About {count:N0}",
        { } count => count.ToString("N0", CultureInfo.CurrentCulture),
    };

    /// <summary>Writes the most important facts of a column.</summary>
    /// <param name="column">Summary.</param>
    /// <returns>A short line.</returns>
    internal static string Line(ColumnSummary column)
    {
        if (column.Rows == 0)
        {
            return "No values";
        }

        var parts = new List<string> { $"{Percent(column.Share)} filled" };
        if (column is { Distinct: { } distinct, Filled: > 0 })
        {
            parts.Add($"{(column.IsDistinctEstimate ? "about " : string.Empty)}{distinct:N0} different");
        }

        if (column is { Minimum: { } minimum, Maximum: { } maximum })
        {
            parts.Add($"{Limit(column, minimum)} to {Limit(column, maximum)}");
        }

        if (column.Average is { } average)
        {
            parts.Add($"average {Number(average)}");
        }

        return string.Join(" · ", parts);
    }

    /// <summary>Describes a column for a screen reader.</summary>
    /// <param name="column">Summary.</param>
    /// <returns>One sentence.</returns>
    internal static string Accessible(ColumnSummary column)
    {
        var parts = new List<string> { column.Name, column.Type, Line(column).Replace(" · ", ", ", StringComparison.Ordinal) };
        foreach (var hint in QualityHint.Find(column))
        {
            parts.Add(hint.Text);
        }

        _ = parts.RemoveAll(string.IsNullOrEmpty);
        return string.Join(", ", parts);
    }

    /// <summary>Lists every fact of a column.</summary>
    /// <param name="column">Summary.</param>
    /// <returns>Names and values.</returns>
    internal static List<(string Name, string Value)> Facts(ColumnSummary column)
    {
        if (column.Rows == 0)
        {
            return [("Rows", "0")];
        }

        var facts = new List<(string Name, string Value)>
        {
            ("Rows", column.Rows.ToString("N0", CultureInfo.CurrentCulture)),
            ("Filled", $"{column.Filled:N0} ({Percent(column.Share)})"),
            ("Empty", $"{column.Empty:N0} ({Percent(1 - column.Share)})"),
            ("Different values", Distinct(column)),
        };
        if (column.Minimum is { } minimum && column.Maximum is { } maximum)
        {
            facts.Add(("Smallest", Exact(column, minimum)));
            facts.Add(("Largest", Exact(column, maximum)));
        }

        if (column.Average is { } average)
        {
            facts.Add(("Average", Number(average)));
        }

        if (column.Quartiles is { } quartiles)
        {
            var about = column.IsQuartileEstimate ? "About " : string.Empty;
            facts.Add(("Middle value", about + column.Text(quartiles.Median)));
            facts.Add(("Middle half", $"{about}{column.Text(quartiles.Lower)} to {column.Text(quartiles.Upper)}"));
        }

        return facts;
    }

    /// <summary>Describes the rows behind the distribution.</summary>
    /// <param name="column">Summary.</param>
    /// <returns>A sentence.</returns>
    internal static string Scope(ColumnSummary column) => column switch
    {
        { IsSampled: false, Rows: 1 } => "From 1 row.",
        { IsSampled: false } => $"From all {StatusText.Rows(column.Rows)}.",
        { IsStart: true } => $"From the first {StatusText.Rows(column.Sampled)}.",
        _ => $"From an even sample of {StatusText.Rows(column.Sampled)}.",
    };

    /// <summary>Writes a calculated number.</summary>
    /// <param name="value">Number.</param>
    /// <returns>Up to six digits after large numbers and more for small ones.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static string Number(double value) => ChartTicks.Full(value);

    /// <summary>Writes the smallest or the largest value in a sentence.</summary>
    /// <param name="column">Summary.</param>
    /// <param name="text">Exact value.</param>
    /// <returns>A long fraction with fewer digits, otherwise the beginning of the value.</returns>
    private static string Limit(ColumnSummary column, string text) =>
        column.Kind is AxisKind.Number && text.Length > NumberLength && text.Contains('.', StringComparison.Ordinal) && double.TryParse(text, CultureInfo.InvariantCulture, out var number)
            ? Number(number)
            : Short(Exact(column, text));

    /// <summary>Writes a value like the average beside it, with separators for thousands.</summary>
    /// <param name="column">Summary.</param>
    /// <param name="text">Exact value.</param>
    /// <returns>A number with all of its digits, or the same text for other values.</returns>
    private static string Exact(ColumnSummary column, string text) =>
        column.Kind is AxisKind.Number && decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var number)
            ? number.ToString($"N{number.Scale}", CultureInfo.CurrentCulture)
            : text;

    /// <summary>Shortens a value.</summary>
    /// <param name="text">Text.</param>
    /// <returns>Its beginning.</returns>
    private static string Short(string text) => text.Length <= ValueLength ? text : $"{text.AsSpan(0, ValueLength - 1)}…";
}
