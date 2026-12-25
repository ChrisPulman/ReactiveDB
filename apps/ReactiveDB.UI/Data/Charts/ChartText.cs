// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Charts;

/// <summary>Words for the parts of a chart.</summary>
internal static class ChartText
{
    /// <summary>Names a shape.</summary>
    /// <param name="kind">Shape.</param>
    /// <returns>Display text.</returns>
    internal static string Name(ChartKind kind) => kind switch
    {
        ChartKind.Line => "Line",
        ChartKind.Area => "Area",
        ChartKind.Bar => "Columns",
        ChartKind.HorizontalBar => "Bars",
        ChartKind.Scatter => "Scatter",
        ChartKind.Pie => "Donut",
        ChartKind.Histogram => "Histogram",
        ChartKind.HeatMap => "Heat map",
        _ => "Box plot",
    };

    /// <summary>Names a way to combine rows.</summary>
    /// <param name="aggregate">Combination.</param>
    /// <returns>Display text.</returns>
    internal static string Name(ChartAggregate aggregate) => aggregate switch
    {
        ChartAggregate.None => "Value",
        ChartAggregate.Count => "Number of rows",
        ChartAggregate.Sum => "Sum",
        ChartAggregate.Average => "Average",
        ChartAggregate.Minimum => "Smallest",
        _ => "Largest",
    };

    /// <summary>Names a length of time.</summary>
    /// <param name="step">Length.</param>
    /// <returns>Display text.</returns>
    internal static string Name(ChartStep step) => step switch
    {
        ChartStep.Automatic => "Automatic",
        ChartStep.Second => "Second",
        ChartStep.Minute => "Minute",
        ChartStep.Hour => "Hour",
        ChartStep.Day => "Day",
        ChartStep.Week => "Week",
        ChartStep.Month => "Month",
        ChartStep.Quarter => "Quarter",
        _ => "Year",
    };

    /// <summary>Names a combined number.</summary>
    /// <param name="aggregate">Combination.</param>
    /// <param name="column">Column name.</param>
    /// <returns>Text such as <c>Sum of amount</c>.</returns>
    internal static string Measure(ChartAggregate aggregate, string column) => aggregate switch
    {
        ChartAggregate.None => column,
        ChartAggregate.Count => $"Rows with {column}",
        _ => $"{Name(aggregate)} of {column}",
    };

    /// <summary>Describes how often a group starts.</summary>
    /// <param name="step">Length of a group.</param>
    /// <returns>An adverb.</returns>
    internal static string Rate(ChartStep step) => step switch
    {
        ChartStep.Second => "every second",
        ChartStep.Minute => "every minute",
        ChartStep.Hour => "hourly",
        ChartStep.Day => "daily",
        ChartStep.Week => "weekly",
        ChartStep.Month => "monthly",
        ChartStep.Quarter => "quarterly",
        _ => "yearly",
    };

    /// <summary>Joins sentences.</summary>
    /// <param name="parts">Sentences, some of which are null.</param>
    /// <returns>One text, or null when there is none.</returns>
    internal static string? Join(params ReadOnlySpan<string?> parts)
    {
        string? result = null;
        foreach (var part in parts)
        {
            result = (result, part) switch
            {
                (_, null) => result,
                (null, _) => part,
                _ => $"{result} {part}",
            };
        }

        return result;
    }
}
