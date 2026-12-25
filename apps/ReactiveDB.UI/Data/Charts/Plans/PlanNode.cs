// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Charts.Plans;

/// <summary>A step that a source takes to answer a query.</summary>
/// <param name="Step">Kind of work.</param>
/// <param name="Title">Plain description.</param>
internal sealed record PlanNode(PlanStep Step, string Title)
{
    /// <summary>Gets more facts, such as the sorted columns, or null.</summary>
    internal string? Detail { get; init; }

    /// <summary>Gets a value indicating whether the facts are a sentence and not SQL.</summary>
    internal bool IsSentence { get; init; }

    /// <summary>Gets the name of the table as the statement uses it, or null.</summary>
    internal string? Table { get; init; }

    /// <summary>Gets the schema of the table, or null when the source does not report it.</summary>
    internal string? Schema { get; init; }

    /// <summary>Gets the condition that removes rows after they were read, or null.</summary>
    internal string? Condition { get; init; }

    /// <summary>Gets the expected number of returned rows, or null.</summary>
    internal double? Expected { get; init; }

    /// <summary>Gets the measured number of returned rows, or null.</summary>
    internal double? Returned { get; init; }

    /// <summary>Gets the measured or known number of rows that were read, or null.</summary>
    internal double? Read { get; init; }

    /// <summary>Gets a value indicating whether the number of read rows is counted and not estimated.</summary>
    internal bool IsCounted { get; init; }

    /// <summary>Gets how often the step ran.</summary>
    internal double Loops { get; init; } = 1;

    /// <summary>Gets the measured time of the step and its inputs in milliseconds, or null.</summary>
    internal double? Milliseconds { get; init; }

    /// <summary>Gets a value indicating whether the step writes to a disk because the memory is too small.</summary>
    internal bool UsesDisk { get; init; }

    /// <summary>Gets the inputs.</summary>
    internal IReadOnlyList<PlanNode> Children { get; init; } = [];

    /// <summary>Gets the measured time without the inputs, or null.</summary>
    internal double? OwnMilliseconds
    {
        get
        {
            if (Milliseconds is not { } total)
            {
                return null;
            }

            foreach (var child in Children)
            {
                total -= child.Milliseconds ?? 0;
            }

            return Math.Max(0, total);
        }
    }

    /// <summary>Gets the measured or expected number of rows that were read, or null. The expected rows of a search are only the matching ones.</summary>
    internal double? Examined => Read ?? (Condition is null ? Expected : null);

    /// <summary>Lists this step and all inputs with their depth.</summary>
    /// <param name="depth">Depth of this step.</param>
    /// <returns>The steps from the result to the tables.</returns>
    internal IEnumerable<(PlanNode Node, int Depth)> Flatten(int depth = 0)
    {
        yield return (this, depth);
        foreach (var child in Children)
        {
            foreach (var entry in child.Flatten(depth + 1))
            {
                yield return entry;
            }
        }
    }
}
