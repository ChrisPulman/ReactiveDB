// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Counts candidate work before duplicate elimination or keyed replacement.</summary>
internal sealed class SqlRecursionBudget
{
    /// <summary>Limits captured once per enumeration.</summary>
    private readonly SqlStatementLimits _limits = SqlStatementLimits.Active;

    /// <summary>Number of candidates produced by all members.</summary>
    private long _rows;

    /// <summary>Logical bytes across all iterations.</summary>
    private long _bytes;

    /// <summary>Number of history entries across the component.</summary>
    private int _history;

    /// <summary>Rows staged across members of this generation.</summary>
    private int _staged;

    /// <summary>Starts the next generation without resetting history or cumulative limits.</summary>
    internal void BeginGeneration() => _staged = 0;

    /// <summary>Stages one admitted row when the operator needs a working relation.</summary>
    /// <param name="rows">Next generation or null for output kept only in the index.</param>
    /// <param name="row">Accepted row.</param>
    internal void Stage(List<Row>? rows, Row row)
    {
        if (rows is null)
        {
            return;
        }

        Stage();
        rows.Add(row);
    }

    /// <summary>Charges a row staged in a spillable generation.</summary>
    internal void Stage()
    {
        _limits.CheckBuffer(_staged + 1L);
        _staged++;
    }

    /// <summary>Charges a new distinct key retained across generations.</summary>
    internal void Admit()
    {
        _limits.CheckBuffer(_history + 1L);
        _history++;
    }

    /// <summary>Admits an ordinary UNION row to the history shared across generations.</summary>
    /// <param name="seen">Member duplicate filter.</param>
    /// <param name="row">Candidate.</param>
    /// <returns>Whether the row was new.</returns>
    internal bool Admit(HashSet<Row> seen, Row row)
    {
        if (_history == _limits.BufferRows && !seen.Contains(row))
        {
            _limits.CheckBuffer(_history + 1L);
        }

        if (!seen.Add(row))
        {
            return false;
        }

        _history++;
        return true;
    }

    /// <summary>Finds a keyed history entry, counting only newly retained keys.</summary>
    /// <typeparam name="T">Key payload.</typeparam>
    /// <param name="entries">Member index.</param>
    /// <param name="row">Candidate.</param>
    /// <returns>Slot for this key.</returns>
    internal ref T? Locate<T>(Dictionary<Row, T> entries, Row row)
        where T : class
    {
        if (_history == _limits.BufferRows && !entries.ContainsKey(row))
        {
            _limits.CheckBuffer(_history + 1L);
        }

        ref var entry = ref System.Runtime.InteropServices.CollectionsMarshal.GetValueRefOrAddDefault(entries, row, out var exists);
        if (!exists)
        {
            _history++;
        }

        return ref entry;
    }

    /// <summary>Charges one candidate, including anchors in generation zero.</summary>
    /// <param name="names">Bound column layout.</param>
    /// <param name="row">Candidate before admission.</param>
    /// <param name="iteration">Recursive generation.</param>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>Logical size of the candidate.</returns>
    /// <exception cref="InvalidOperationException">A recursive query limit was exceeded.</exception>
    internal long Charge(string[] names, IReadOnlyDictionary<string, object?> row, long iteration, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (iteration > _limits.Iterations)
        {
            throw new InvalidOperationException("Recursive query exceeded recursive_max_iterations.");
        }

        _rows++;
        if (_rows > _limits.Rows)
        {
            throw new InvalidOperationException("Recursive query exceeded recursive_max_rows.");
        }

        var bytes = SqlRecursiveSize.Measure(names, row, _limits.Bytes - _bytes, token);
        _bytes += bytes;
        return bytes;
    }
}
