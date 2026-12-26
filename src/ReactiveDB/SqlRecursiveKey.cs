// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Resolves key columns and reusable payload reductions for a recursive relation.</summary>
internal sealed class SqlRecursiveKey
{
    /// <summary>Output positions shared by all reduced rows.</summary>
    private readonly Dictionary<string, int> _positions;

    /// <summary>Empty reduction states copied for each new key.</summary>
    private readonly SqlAggregate<Row>.Payload[] _template;

    /// <summary>Output position of each reduction.</summary>
    private readonly int[] _targets;

    /// <summary>Initializes a new instance of the <see cref="SqlRecursiveKey"/> class.</summary>
    /// <param name="seed">Recursive output names and comparison policies.</param>
    /// <param name="specification">Key columns and aggregate calls.</param>
    /// <exception cref="FormatException">Missing, duplicated or unknown key or aggregate column.</exception>
    internal SqlRecursiveKey(SqlResult seed, string specification)
    {
        var names = seed.Names;
        var policies = seed.Origin!.Collations;
        var positions = new Dictionary<string, int>(names.Length, StringComparer.OrdinalIgnoreCase);
        var columns = new Dictionary<string, Func<Row, object?>>(names.Length, StringComparer.OrdinalIgnoreCase);
        foreach (var name in names)
        {
            positions.Add(name, positions.Count);
            Func<Row, object?> read = row => row[name];
            columns.Add(name, policies is null ? read : SqlCollatedReader<Row>.Attach(read, policies[positions[name]]));
        }

        var keys = new List<string>();
        var targets = new List<int>();
        var template = new List<SqlAggregate<Row>.Payload>();
        var assigned = new HashSet<int>();
        foreach (var term in SqlGrammar.Split(specification))
        {
            var call = SqlGrammar.AggregateCall.Match(term);
            var name = call.Success ? call.Groups["argument"].Value.Trim() : term;
            if (!positions.TryGetValue(name, out var index) || !assigned.Add(index))
            {
                throw new FormatException($"Unknown or repeated USING KEY column '{name}'.");
            }

            if (call.Success)
            {
                targets.Add(index);
                template.Add(new(term, columns));
            }
            else
            {
                keys.Add(names[index]);
            }
        }

        if (keys.Count == 0)
        {
            throw new FormatException("USING KEY requires at least one key column.");
        }

        _positions = positions;
        _template = [.. template];
        _targets = [.. targets];
        Keys = new([.. keys], Align(keys, positions, policies));
        Contents = new(names, policies);
    }

    /// <summary>Gets the comparison for key lookup.</summary>
    internal SqlSet.RowComparer Keys { get; }

    /// <summary>Gets the comparison for convergence.</summary>
    internal SqlSet.RowComparer Contents { get; }

    /// <summary>Creates private reduction states for one key.</summary>
    /// <returns>Uninitialized accumulators.</returns>
    internal SqlAggregate<Row>.Payload[] Create() => [.. _template];

    /// <summary>Combines the most recent row with finalized aggregate columns.</summary>
    /// <param name="last">Last candidate for a key.</param>
    /// <param name="states">Per-key reductions.</param>
    /// <returns>Stable result for the next iteration.</returns>
    internal Row Finish(Row last, SqlAggregate<Row>.Payload[] states)
    {
        if (states.Length == 0)
        {
            return last;
        }

        var values = new object?[_positions.Count];
        foreach (var pair in _positions)
        {
            values[pair.Value] = last[pair.Key];
        }

        for (var index = 0; index < states.Length; index++)
        {
            values[_targets[index]] = states[index].Result();
        }

        return new SqlOutputRow(_positions, values);
    }

    /// <summary>Maps key positions to their actual output columns.</summary>
    /// <param name="keys">Key labels in declaration order.</param>
    /// <param name="positions">Output ordinals.</param>
    /// <param name="policies">All output policies.</param>
    /// <returns>Comparison policies in key order.</returns>
    private static SqlCollation?[]? Align(List<string> keys, Dictionary<string, int> positions, SqlCollation?[]? policies)
    {
        if (policies is null)
        {
            return null;
        }

        var result = new SqlCollation?[keys.Count];
        for (var index = 0; index < keys.Count; index++)
        {
            result[index] = policies[positions[keys[index]]];
        }

        return result;
    }
}
