// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Frozen;

namespace ReactiveDB;

/// <summary>Builds operators and their relationships from the fields recorded while binding.</summary>
internal sealed class SqlExplainTree
{
    /// <summary>Row counter of a bound scan.</summary>
    private const string SourceRows = "source_rows";

    /// <summary>First field and default operator name of a SELECT pipeline.</summary>
    private const string Projection = "projection";

    /// <summary>Fields that start an operator over the inputs bound before it.</summary>
    private static readonly FrozenDictionary<string, string> Operators = FrozenDictionary.ToFrozenDictionary(
        new Dictionary<string, string> { ["join"] = "join", ["set_execution"] = "set", ["recursion_execution"] = "recursion" },
        StringComparer.Ordinal);

    /// <summary>Fields of a completed SELECT pipeline.</summary>
    private static readonly FrozenSet<string> Pipeline = FrozenSet.ToFrozenSet(
        ["filter", "order", "limit", "offset", "aggregate", "window", "window_execution", "vectorized", "vectorized_batches", "aggregate_workers", "sort"],
        StringComparer.Ordinal);

    /// <summary>Whether counters hold values of a completed execution.</summary>
    private readonly bool _measured;

    /// <summary>Open bindings, innermost last.</summary>
    private readonly Stack<Frame> _frames = new([new(SqlExplainScope.Input)]);

    /// <summary>Initializes a new instance of the <see cref="SqlExplainTree"/> class.</summary>
    /// <param name="measured">Whether counters hold values of a completed execution.</param>
    private SqlExplainTree(bool measured) => _measured = measured;

    /// <summary>Builds the plan.</summary>
    /// <param name="rows">Recorded fields and scope markers.</param>
    /// <param name="measured">Whether counters hold values of a completed execution.</param>
    /// <returns>The final operator of the statement.</returns>
    internal static SqlExplainNode Build(List<object?[]> rows, bool measured)
    {
        var tree = new SqlExplainTree(measured);
        foreach (var row in rows)
        {
            if (row[0] is string key)
            {
                tree.Add(key, tree.Read(row[1]));
            }
            else if (row[1] is string role)
            {
                tree._frames.Push(new(role));
            }
            else if (row[1] is SqlExplainLocal local)
            {
                tree.Link(local);
            }
            else
            {
                tree.Close();
            }
        }

        var statement = tree._frames.Pop();
        if (statement.Complete() is { } root)
        {
            return root;
        }

        root = new("query");
        root.Take(statement.Nodes, true);
        return root;
    }

    /// <summary>Reads a counter only after an execution.</summary>
    /// <param name="value">Recorded value.</param>
    /// <returns>Text, a measured number, or null when it is not known.</returns>
    private object? Read(object? value) => value switch
    {
        SqlVectorizedPlan plan => _measured ? plan.Batches : null,
        SqlExplainCounter counter => _measured ? counter.Rows : null,
        _ => value,
    };

    /// <summary>Applies one field to the innermost binding.</summary>
    /// <param name="key">Field name.</param>
    /// <param name="value">Field value.</param>
    private void Add(string key, object? value)
    {
        var frame = _frames.Peek();
        if (key == SourceRows)
        {
            frame.Read((long?)value);
        }
        else if (Operators.TryGetValue(key, out var kind))
        {
            var node = new SqlExplainNode(kind);
            node.Properties.Add((key, value));
            node.Take(frame.Nodes, false);
            frame.Nodes.Add(node);
        }
        else if (key == Projection)
        {
            frame.Project(value);
        }
        else if (Pipeline.Contains(key))
        {
            var node = frame.Nodes[^1];
            node.Properties.Add((key, value));
            if (key is "aggregate" or "window" && Equals(value, bool.TrueString))
            {
                node.Operator = key;
            }
        }
        else
        {
            frame.Fields.Add((key, value));
        }
    }

    /// <summary>Sets a derived table aside until a binding reads it, and then makes it an input there.</summary>
    /// <param name="local">Defined or read relation.</param>
    private void Link(SqlExplainLocal local)
    {
        var current = _frames.Peek();
        if (local.Defined)
        {
            current.Keep(local.Name);
            return;
        }

        foreach (var frame in _frames)
        {
            if (!frame.Locals.Remove(local.Name, out var node))
            {
                continue;
            }

            current.Nodes.Add(node);
            return;
        }
    }

    /// <summary>Completes the innermost binding and gives its operators to the enclosing one.</summary>
    private void Close()
    {
        var frame = _frames.Pop();
        var enclosing = _frames.Peek();
        var outer = enclosing.Nodes;
        var root = frame.Complete();
        enclosing.Bound = root;
        if (root is null)
        {
            outer.AddRange(frame.Nodes);
            return;
        }

        root.Role = frame.Role;
        if (frame.Role == SqlExplainScope.Step)
        {
            // The recursion operator is recorded before its members are bound.
            outer.FindLast(static node => node.Operator == "recursion")!.Inputs.Add(root);
        }
        else
        {
            outer.Add(root);
        }
    }

    /// <summary>Operators and scan fields of one open binding.</summary>
    /// <param name="role">Relationship to the enclosing node.</param>
    private sealed class Frame(string role)
    {
        /// <summary>Gets the relationship to the enclosing node.</summary>
        internal string Role => role;

        /// <summary>Gets the operators that no other operator reads yet.</summary>
        internal List<SqlExplainNode> Nodes { get; } = [];

        /// <summary>Gets the derived tables that no operator reads yet.</summary>
        internal Dictionary<string, SqlExplainNode> Locals { get; } = SqlSession.CreateRegistry<SqlExplainNode>();

        /// <summary>Gets or sets the final operator of the nested binding that was completed last.</summary>
        internal SqlExplainNode? Bound { get; set; }

        /// <summary>Gets the fields of the scan that is being bound.</summary>
        internal List<(string Name, object? Value)> Fields { get; } = [];

        /// <summary>Sets the derived table that was bound last aside.</summary>
        /// <param name="name">Internal relation name.</param>
        internal void Keep(string name)
        {
            if (Bound is null)
            {
                return;
            }

            _ = Nodes.Remove(Bound);
            Locals.Add(name, Bound);
        }

        /// <summary>Finds the final operator and gives it all operators without a reader.</summary>
        /// <returns>The final operator, or null when only subqueries and definitions were bound.</returns>
        internal SqlExplainNode? Complete()
        {
            var root = Nodes.FindLast(static node => node.Role == SqlExplainScope.Input);
            Nodes.AddRange(Locals.Values);
            if (root is null)
            {
                return null;
            }

            _ = Nodes.Remove(root);
            root.Take(Nodes, true);
            return root;
        }

        /// <summary>Attaches a row counter to the scanned operator.</summary>
        /// <param name="rows">Measured rows, or null when they are not known.</param>
        internal void Read(long? rows)
        {
            var inputs = Nodes.FindAll(static node => node.Role == SqlExplainScope.Input);
            if (Fields.Count == 0 && inputs is [var only])
            {
                only.Rows = rows;
                return;
            }

            var scan = new SqlExplainNode(Fields.Count == 0 ? "source" : "scan") { Rows = rows };
            scan.Properties.AddRange(Fields);
            Fields.Clear();
            scan.Take(Nodes, false);
            Nodes.Add(scan);
        }

        /// <summary>Starts the SELECT pipeline that reads everything bound so far.</summary>
        /// <param name="columns">Projection labels.</param>
        internal void Project(object? columns)
        {
            var node = new SqlExplainNode(Projection);
            node.Properties.Add((Projection, columns));
            node.Take(Nodes, true);
            Nodes.Add(node);
        }
    }
}
