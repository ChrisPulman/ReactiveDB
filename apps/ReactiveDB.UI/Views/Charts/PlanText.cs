// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Charts;
using ReactiveDB.UI.Data.Charts.Plans;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Views.Charts;

/// <summary>Describes a plan in plain words.</summary>
internal static class PlanText
{
    /// <summary>Milliseconds of a second.</summary>
    private const double Second = 1000;

    /// <summary>Writes the numbers of a step.</summary>
    /// <param name="node">Step.</param>
    /// <returns>Rows, repetitions and time, or empty text.</returns>
    internal static string Facts(PlanNode node)
    {
        var parts = new List<string>();
        Add("reads ", node.Read);
        Add("returned ", node.Returned);
        Add("expected ", node.Expected * node.Loops);
        if (node.Loops > 1)
        {
            parts.Add($"ran {node.Loops:N0} times");
        }

        if (node.Milliseconds is { } time)
        {
            parts.Add(Time(time));
        }

        return string.Join(" · ", parts);

        void Add(string text, double? rows)
        {
            if (rows is { } count)
            {
                parts.Add(text + StatusText.Rows((long)Math.Round(count)));
            }
        }
    }

    /// <summary>Writes a time.</summary>
    /// <param name="milliseconds">Time in milliseconds.</param>
    /// <returns>Two decimals for very short times.</returns>
    internal static string Time(double milliseconds) => milliseconds switch
    {
        < 1 => $"{milliseconds:0.00} ms",
        < Second => $"{milliseconds:0.#} ms",
        _ => StatusText.Duration(TimeSpan.FromMilliseconds(milliseconds)),
    };

    /// <summary>Summarizes a plan.</summary>
    /// <param name="plan">Plan.</param>
    /// <returns>A sentence about the numbers.</returns>
    internal static string Summary(PlanResult plan)
    {
        if (!plan.IsMeasured)
        {
            return "Estimated without running the query.";
        }

        var returned = plan.Returned is { } rows ? $" and returned {StatusText.Rows((long)rows)}" : string.Empty;
        return plan.Milliseconds is { } time ? $"Measured. The query took {Time(time)}{returned}." : $"Measured. The query ran{returned}.";
    }

    /// <summary>Describes a step for a screen reader.</summary>
    /// <param name="node">Step.</param>
    /// <param name="depth">Number of steps above it.</param>
    /// <returns>One sentence.</returns>
    internal static string Accessible(PlanNode node, int depth) =>
        ChartText.Join($"Level {depth + 1}: {node.Title}.", node.Detail is null ? null : $"{node.Detail}.", Facts(node).Replace(" · ", ", ", StringComparison.Ordinal)) ?? string.Empty;
}
