// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Charts.Plans;

/// <summary>How a source answers a query.</summary>
/// <param name="Nodes">Steps, starting with the result.</param>
/// <param name="Source">Unchanged text of the source.</param>
internal sealed record PlanResult(IReadOnlyList<PlanNode> Nodes, string Source)
{
    /// <summary>Gets a value indicating whether the query ran, so that the numbers are measured.</summary>
    internal bool IsMeasured { get; init; }

    /// <summary>Gets the measured time in milliseconds, or null.</summary>
    internal double? Milliseconds { get; init; }

    /// <summary>Gets the number of rows of the result, or null.</summary>
    internal double? Returned { get; init; }

    /// <summary>Gets a sentence about the limits of the plan, or null.</summary>
    internal string? Note { get; init; }

    /// <summary>Gets warnings and advice.</summary>
    internal IReadOnlyList<PlanFinding> Findings { get; init; } = [];

    /// <summary>Lists all steps with their depth.</summary>
    /// <returns>The steps from the result to the tables.</returns>
    internal IEnumerable<(PlanNode Node, int Depth)> Flatten()
    {
        foreach (var node in Nodes)
        {
            foreach (var entry in node.Flatten())
            {
                yield return entry;
            }
        }
    }
}
