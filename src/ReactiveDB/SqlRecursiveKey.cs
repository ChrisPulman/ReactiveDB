// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Resolves key columns and reusable payload reductions for a recursive relation.</summary>
internal sealed class SqlRecursiveKey
{
    /// <summary>Allowance for managed objects around logical cell bytes.</summary>
    internal const int ObjectFactor = 2;

    /// <summary>Fixed charge for a dictionary entry, slot and collection capacity.</summary>
    private const int SlotOverhead = 256;

    /// <summary>Fixed charge for each accumulator.</summary>
    private const int StateBytes = 512;

    /// <summary>Output positions shared by all reduced rows.</summary>
    private readonly Dictionary<string, int> _positions;

    /// <summary>Empty reduction states copied for each new key.</summary>
    private readonly SqlAggregate<Row>.Payload[] _template;

    /// <summary>Output position of each reduction.</summary>
    private readonly int[] _targets;

    /// <summary>Key columns in declaration order.</summary>
    private readonly string[] _keyNames;

    /// <summary>Initializes a new instance of the <see cref="SqlRecursiveKey"/> class.</summary>
    /// <param name="seed">Recursive output names and comparison policies.</param>
    /// <param name="specification">Key columns and aggregate calls.</param>
    /// <exception cref="FormatException">Missing, duplicated or unknown key or aggregate column.</exception>
    internal SqlRecursiveKey(SqlResult seed, string specification)
    {
        var names = seed.Names;
        var policies = seed.Origin!.Policies;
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
                throw new FormatException($"Unknown or repeated USING KEY column '{SqlQuotedNames.Decode(name)}'.");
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
        _keyNames = [.. keys];
        Names = names;
        var keyPolicies = Align(keys, positions, policies);
        Keys = new(_keyNames, keyPolicies);
        Tuples = new(SqlTextPolicy.Resolve(keyPolicies));
        Contents = new(names, policies);
    }

    /// <summary>Gets the output columns in projection order.</summary>
    internal string[] Names { get; }

    /// <summary>Gets the tuple comparison that matches <see cref="Keys"/>.</summary>
    internal SqlKeyComparer Tuples { get; }

    /// <summary>Gets the comparison for key lookup.</summary>
    internal SqlSet.RowComparer Keys { get; }

    /// <summary>Gets the comparison for convergence.</summary>
    internal SqlSet.RowComparer Contents { get; }

    /// <summary>Selects packed generations when the statement has a byte budget and every reduction has a bounded state.</summary>
    /// <param name="relation">Recursive output names and comparison policies.</param>
    /// <param name="specification">Key columns and aggregate calls, or null for ordinary recursion.</param>
    /// <returns>Whether the relation can spill its state.</returns>
    internal static bool Packs(SqlResult relation, string? specification) =>
        SqlStatementLimits.Active.QueryMemoryBytes < long.MaxValue
        && (specification is null || Array.TrueForAll(new SqlRecursiveKey(relation, specification)._template, static state => state.Spillable));

    /// <summary>Creates an empty index with SQL key equality.</summary>
    /// <typeparam name="TKey">Key representation.</typeparam>
    /// <typeparam name="T">Key payload.</typeparam>
    /// <param name="comparer">Key comparison.</param>
    /// <returns>Empty index.</returns>
    internal static Dictionary<TKey, T> CreateIndex<TKey, T>(IEqualityComparer<TKey> comparer)
        where TKey : notnull =>
#if NET11_0_OR_GREATER
        [with(comparer)];
#else
        new(comparer);
#endif

    /// <summary>Charges a retained key with its row and one possible endpoint per reduction.</summary>
    /// <param name="bytes">Logical row size.</param>
    /// <returns>Conservative byte charge.</returns>
    internal long Charge(long bytes) => SlotOverhead + (ObjectFactor * bytes) + (_template.Length * (StateBytes + (ObjectFactor * bytes)));

    /// <summary>Reads the key columns once.</summary>
    /// <param name="row">Candidate or published row.</param>
    /// <returns>Owned tuple.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal object?[] ReadKey(Row row) => Read(row, _keyNames);

    /// <summary>Reads all output columns in projection order.</summary>
    /// <param name="row">Candidate or published row.</param>
    /// <returns>Owned cells.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal object?[] ReadCells(Row row) => Read(row, Names);

    /// <summary>Restores a row from cells in projection order.</summary>
    /// <param name="cells">Owned cells.</param>
    /// <returns>Row with the output labels.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Row CreateRow(object?[] cells) => new SqlOutputRow(_positions, cells);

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

    /// <summary>Copies named cells.</summary>
    /// <param name="row">Source row.</param>
    /// <param name="names">Columns to copy.</param>
    /// <returns>Owned cells.</returns>
    private static object?[] Read(Row row, string[] names)
    {
        var cells = new object?[names.Length];
        for (var index = 0; index < cells.Length; index++)
        {
            cells[index] = row[names[index]];
        }

        return cells;
    }

    /// <summary>Maps key positions to their actual output columns.</summary>
    /// <param name="keys">Key labels in declaration order.</param>
    /// <param name="positions">Output ordinals.</param>
    /// <param name="policies">All output policies.</param>
    /// <returns>Comparison policies in key order.</returns>
    private static SqlTextPolicy[]? Align(List<string> keys, Dictionary<string, int> positions, SqlTextPolicy[]? policies)
    {
        if (policies is null)
        {
            return null;
        }

        var result = new SqlTextPolicy[keys.Count];
        for (var index = 0; index < keys.Count; index++)
        {
            result[index] = policies[positions[keys[index]]];
        }

        return result;
    }
}
