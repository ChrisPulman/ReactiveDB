// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>One operator of a structured plan.</summary>
/// <param name="kind">Operator name.</param>
internal sealed class SqlExplainNode(string kind)
{
    /// <summary>Gets or sets the operator name.</summary>
    internal string Operator { get; set; } = kind;

    /// <summary>Gets or sets the relationship to the parent.</summary>
    internal string Role { get; set; } = SqlExplainScope.Input;

    /// <summary>Gets or sets the measured rows, or null when they are not known.</summary>
    internal long? Rows { get; set; }

    /// <summary>Gets the plan fields in binding order.</summary>
    internal List<(string Name, object? Value)> Properties { get; } = [];

    /// <summary>Gets the child operators in binding order.</summary>
    internal List<SqlExplainNode> Inputs { get; } = [];

    /// <summary>Takes ownership of child operators.</summary>
    /// <param name="nodes">Bound operators; the taken ones are removed.</param>
    /// <param name="all">Whether to take subqueries and definitions as well as inputs.</param>
    internal void Take(List<SqlExplainNode> nodes, bool all)
    {
        Inputs.AddRange(nodes.FindAll(node => all || node.Role == SqlExplainScope.Input));
        _ = nodes.RemoveAll(node => all || node.Role == SqlExplainScope.Input);
    }
}
