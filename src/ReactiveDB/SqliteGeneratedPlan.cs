// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Compiles the virtual fields of a single snapshot scan in dependency order.</summary>
[System.Diagnostics.DebuggerDisplay("Columns = {_readers.Length}")]
internal sealed class SqliteGeneratedPlan
{
    /// <summary>Maximum number of virtual columns on one evaluation path.</summary>
    private const int MaximumDepth = 16;

    /// <summary>Maximum number of virtual evaluations for one requested field, including repeated dependencies.</summary>
    private const int MaximumWork = 256;

    /// <summary>Declaration names mapped to ordinal positions.</summary>
    private readonly Dictionary<string, SqliteColumnInfo> _names;

    /// <summary>Compiled accessors, shared between all references and rows.</summary>
    private readonly Func<SqliteLogicalRow, object?>[] _readers;

    /// <summary>Expansion work per field. A negative value identifies a pending dependency.</summary>
    private readonly int[] _work;

    /// <summary>Longest dependency chain beneath each field.</summary>
    private readonly int[] _depth;

    /// <summary>Trusted application callbacks for this enumeration.</summary>
    private readonly SqliteFunctionScope _functions;

    /// <summary>Initializes a new instance of the <see cref="SqliteGeneratedPlan"/> class.</summary>
    /// <param name="columns">Validated table layout.</param>
    /// <param name="functions">Application functions.</param>
    private SqliteGeneratedPlan(IReadOnlyList<SqliteColumnInfo> columns, SqliteFunctionScope functions)
    {
#if NET11_0_OR_GREATER
        _names = [with(columns.Count, SqliteNameComparer.Instance)];
#else
        _names = new(columns.Count, SqliteNameComparer.Instance);
#endif
        _functions = functions;
        _readers = new Func<SqliteLogicalRow, object?>[columns.Count];
        _work = new int[columns.Count];
        _depth = new int[columns.Count];
        foreach (var column in columns)
        {
            _names.Add(column.Name, column);
        }
    }

    /// <summary>Returns accessors in declaration order, or null for an entirely physical layout.</summary>
    /// <param name="table">Snapshot table.</param>
    /// <param name="functions">Application functions.</param>
    /// <returns>One accessor per column when virtual fields are present.</returns>
    internal static Func<SqliteLogicalRow, object?>[]? Bind(SqliteTableInfo table, SqliteFunctionScope functions = default)
    {
        for (var i = 0; i < table.Columns.Count; i++)
        {
            if (!table.Columns[i].IsVirtual)
            {
                continue;
            }

            var plan = new SqliteGeneratedPlan(table.Columns, functions);
            foreach (var column in table.Columns)
            {
                plan.BindColumn(column, 0);
            }

            return plan._readers;
        }

        return null;
    }

    /// <summary>Compiles a secondary key using the table's physical and virtual readers.</summary>
    /// <param name="table">Source table.</param>
    /// <param name="tokens">Index declaration.</param>
    /// <param name="position">Start of the term, advanced on success.</param>
    /// <param name="functions">Application functions.</param>
    /// <returns>Bound expression without column affinity.</returns>
    internal static Func<SqliteLogicalRow, object?> BindIndex(SqliteTableInfo table, string[] tokens, ref int position, SqliteFunctionScope functions)
    {
        var plan = new SqliteGeneratedPlan(table.Columns, functions);
        return SqliteGeneratedExpression.BindTerm(tokens, ref position, Resolve, functions);

        Func<SqliteLogicalRow, object?> Resolve(string name)
        {
            if (!plan._names.TryGetValue(name, out var column))
            {
                throw new NotSupportedException("Unknown SQLite index expression column.");
            }

            plan.BindColumn(column, 0);
            return plan._readers[column.Ordinal];
        }
    }

    /// <summary>Binds a physical column without retaining dependency tracking state.</summary>
    /// <param name="column">Physical record slot.</param>
    /// <returns>Field reader.</returns>
    private static Func<SqliteLogicalRow, object?> Physical(SqliteColumnInfo column) => row => row.Read(column);

    /// <summary>Captures only the compiled operation and affinity for the lifetime of the scan.</summary>
    /// <param name="evaluate">Expression result.</param>
    /// <param name="affinity">Column affinity.</param>
    /// <returns>Typed virtual field getter.</returns>
    private static Func<SqliteLogicalRow, object?> ApplyAffinity(Func<SqliteLogicalRow, object?> evaluate, SqliteAffinity affinity) =>
        row => SqliteGeneratedAffinity.Apply(evaluate(row), affinity);

    /// <summary>Binds a column once, independently of its declaration order.</summary>
    /// <param name="column">Column to bind.</param>
    /// <param name="level">Active virtual dependencies.</param>
    /// <exception cref="NotSupportedException">A dependency is cyclic, missing or exceeds the resource budget.</exception>
    private void BindColumn(SqliteColumnInfo column, int level)
    {
        var ordinal = column.Ordinal;
        if (_readers[ordinal] is not null)
        {
            return;
        }

        if (!column.IsVirtual)
        {
            _readers[ordinal] = Physical(column);
            return;
        }

        if (_work[ordinal] < 0 || level >= MaximumDepth)
        {
            throw new NotSupportedException("Cyclic or excessively deep virtual column dependency.");
        }

        _work[ordinal] = -1;
        var work = 1;
        var depth = 1;
        var evaluate = SqliteGeneratedExpression.Bind(column.GeneratedSql!, Resolve, _functions);
        _readers[ordinal] = ApplyAffinity(evaluate, column.Affinity);
        _work[ordinal] = work;
        _depth[ordinal] = depth;

        Func<SqliteLogicalRow, object?> Resolve(string name)
        {
            if (!_names.TryGetValue(name, out var dependency))
            {
                throw new NotSupportedException("Unknown SQLite generated column dependency.");
            }

            BindColumn(dependency, level + 1);
            var index = dependency.Ordinal;
            work += _work[index];
            depth = Math.Max(depth, _depth[index] + 1);
            if (work > MaximumWork || depth > MaximumDepth)
            {
                throw new NotSupportedException("SQLite generated column dependency limit exceeded.");
            }

            return _readers[index];
        }
    }
}
