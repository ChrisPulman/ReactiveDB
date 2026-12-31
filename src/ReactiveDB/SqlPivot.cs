// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

using Cells = System.Collections.Generic.Dictionary<object?[], ReactiveDB.SqlAggregate<System.Collections.Generic.IReadOnlyDictionary<string, object?>>.Payload[]>;
using Payload = ReactiveDB.SqlAggregate<System.Collections.Generic.IReadOnlyDictionary<string, object?>>.Payload;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Reduces source rows into a sparse array of aggregate states for each grouping key.</summary>
internal sealed class SqlPivot
{
    /// <summary>Skips literals and function names when inferring the remaining grouping columns.</summary>
    private static readonly Regex References = new(
        @"'(?:[^']|'')*'|\w+\s*\(|\w+",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    /// <summary>Bound input.</summary>
    private readonly SqlResult _source;

    /// <summary>Grouping keys in output order.</summary>
    private readonly string[] _groups;

    /// <summary>Group declarations in output order.</summary>
    private readonly string?[] _groupTypes;

    /// <summary>Explicit group comparison policies, when present.</summary>
    private readonly SqlTextPolicy[]? _policies;

    /// <summary>Measure declarations in category order.</summary>
    private readonly string?[] _measureTypes;

    /// <summary>Column selectors and domains.</summary>
    private readonly SqlPivotAxis[] _axes;

    /// <summary>One fresh state template per measure.</summary>
    private readonly Payload[] _empty;

    /// <summary>Names appended to each generated category.</summary>
    private readonly string[] _suffixes;

    /// <summary>Initializes a new instance of the <see cref="SqlPivot"/> class.</summary>
    /// <param name="syntax">Pivot clauses.</param>
    /// <param name="source">Bound input.</param>
    /// <exception cref="ArgumentException">Unknown group name.</exception>
    internal SqlPivot(SqlPivotSyntax syntax, SqlResult source)
    {
        _source = source;
        var columns = SqlVirtualColumns.Columns(source, source.Names, SqlTableSource.OutputTypes(source.Names.Length, source.Origin));
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        _axes = Array.ConvertAll(syntax.Axes, term => new SqlPivotAxis(term, columns, used));
        _empty = new Payload[syntax.Measures.Length];
        _suffixes = new string[_empty.Length];
        _measureTypes = new string?[_empty.Length];
        for (var i = 0; i < _empty.Length; i++)
        {
            var term = syntax.Measures[i];
            var alias = SqlGrammar.ColumnAlias.Match(term);
            var call = alias.Success ? alias.Groups["input"].Value : term;
            _empty[i] = new(call, columns);
            _suffixes[i] = Suffix(call, alias);
            _measureTypes[i] = _empty[i].ResultType(call);
            foreach (var match in References.EnumerateMatches(call))
            {
                _ = used.Add(call.Substring(match.Index, match.Length));
            }
        }

        _groups = syntax.Groups ?? Array.FindAll(source.Names, name => !used.Contains(name));
        _groupTypes = new string?[_groups.Length];
        for (var i = 0; i < _groups.Length; i++)
        {
            if (!columns.TryGetValue(_groups[i], out var read))
            {
                throw new ArgumentException($"Unknown grouping column '{SqlQuotedNames.Decode(_groups[i])}'.", nameof(syntax));
            }

            _groupTypes[i] = SqlTypeInspection.Declaration(read);
            if (SqlCollatedReader<Row>.Of(read) is not { IsDefined: true } policy)
            {
                continue;
            }

            _policies ??= new SqlTextPolicy[_groups.Length];
            _policies[i] = policy;
        }
    }

    /// <summary>Returns an immediate schema for explicit lists, or discovers categories during the scan.</summary>
    /// <param name="token">Cancellation.</param>
    /// <returns>Pivoted relation.</returns>
    internal SqlResult Bind(CancellationToken token)
    {
        if (Array.Exists(_axes, static axis => axis.Dynamic))
        {
            return new SqlDeferred(DiscoverAsync, token).Result;
        }

        var layout = new SqlPivotLayout(_groups, _axes, _suffixes);
        return Result(layout, Run(layout, token));
    }

    /// <summary>Collects categories for every dimension even when another excludes the row.</summary>
    /// <param name="row">Source row.</param>
    /// <param name="key">Composite column tuple.</param>
    /// <param name="axes">Axes for this scan.</param>
    /// <param name="limits">Category limits.</param>
    /// <returns>The complete tuple or null when a dimension is missing.</returns>
    private static object?[]? Composite(Row row, object?[] key, SqlPivotAxis[] axes, SqlStatementLimits limits)
    {
        var included = true;
        for (var i = 0; i < axes.Length; i++)
        {
            key[i] = axes[i].Read(row, limits);
            included &= key[i] is not null;
        }

        return included ? key : null;
    }

    /// <summary>Creates the index of occupied cells.</summary>
    /// <returns>Empty column lookup.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private Cells CreateCells()
    {
        var cells = new Dictionary<object?[], Payload[]>(_axes.Length == 1 ? ReferenceEqualityComparer.Instance : SqlKeyComparer.Instance);
        return cells;
    }

    /// <summary>Formats a measure's contribution to the output name.</summary>
    /// <param name="call">Reduction expression.</param>
    /// <param name="alias">Optional alias.</param>
    /// <returns>Column suffix.</returns>
    private string Suffix(string call, Match alias)
    {
        if (_axes.Length == 0)
        {
            return alias.Success ? SqlQuotedNames.Decode(SqlIdentifier.Decode(alias.Groups["output"].Value)) : call;
        }

        if (alias.Success)
        {
            return $"_{SqlQuotedNames.Decode(SqlIdentifier.Decode(alias.Groups["output"].Value))}";
        }

        return _empty.Length == 1 ? string.Empty : $"_{call.ToLowerInvariant()}";
    }

    /// <summary>Discovers the schema while building the same states used for output.</summary>
    /// <param name="token">Cancellation.</param>
    /// <returns>Result with a complete schema.</returns>
    private async ValueTask<SqlResult> DiscoverAsync(CancellationToken token)
    {
        var axes = Array.ConvertAll(_axes, static axis => axis.ForScan());
        var groups = await ReduceAsync(axes, token).ConfigureAwait(false);
        var layout = new SqlPivotLayout(_groups, axes, _suffixes);
        return Result(layout, Project(groups, layout).ToAsyncEnumerable());
    }

    /// <summary>Repeats the bound measure declarations for each generated category.</summary>
    /// <param name="layout">Resolved output layout.</param>
    /// <param name="rows">Deferred projection.</param>
    /// <returns>Result with typed group and measure columns.</returns>
    private SqlResult Result(SqlPivotLayout layout, IAsyncEnumerable<Row> rows)
    {
        if (_groups.Length == 0 && Array.TrueForAll(_measureTypes, static type => type is null))
        {
            return new(layout.Names, rows);
        }

        var types = new string?[layout.Names.Length];
        _groupTypes.CopyTo(types, 0);
        for (var i = _groups.Length; i < types.Length; i += _measureTypes.Length)
        {
            _measureTypes.CopyTo(types, i);
        }

        SqlTextPolicy[]? policies = null;
        if (_policies is not null)
        {
            policies = new SqlTextPolicy[types.Length];
            _policies.CopyTo(policies, 0);
        }

        return new(layout.Names, rows, new(null, Match.Empty, types) { Policies = policies });
    }

    /// <summary>Executes a fixed-width pivot.</summary>
    /// <param name="layout">Fixed output layout.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>Wide rows.</returns>
    private async IAsyncEnumerable<Row> Run(SqlPivotLayout layout, [EnumeratorCancellation] CancellationToken token)
    {
        var groups = await ReduceAsync(_axes, token).ConfigureAwait(false);
        foreach (var row in Project(groups, layout))
        {
            token.ThrowIfCancellationRequested();
            yield return row;
        }
    }

    /// <summary>Projects each distinct row key in first-seen order.</summary>
    /// <param name="groups">Sparse states.</param>
    /// <param name="layout">Column labels.</param>
    /// <returns>Output rows.</returns>
    private IEnumerable<Row> Project(Dictionary<object?[], Cells> groups, SqlPivotLayout layout)
    {
        foreach (var pair in groups)
        {
            yield return layout.Project(pair.Key, pair.Value, _empty);
        }
    }

    /// <summary>Consumes one asynchronous input and reuses key buffers until insertion.</summary>
    /// <param name="axes">Axes scoped to this scan.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>Occupied cells by group.</returns>
    private async ValueTask<Dictionary<object?[], Cells>> ReduceAsync(SqlPivotAxis[] axes, CancellationToken token)
    {
        var limits = SqlStatementLimits.Active;
        var budget = SqlReductionBudget.Create(limits);
        var inputs = budget is null ? null : Array.ConvertAll(_empty, item => item.BuffersInputs ? new SqlReductionBudget(limits) : null);
        var groups = new Dictionary<object?[], Cells>(_policies is null ? SqlKeyComparer.Instance : new SqlKeyComparer(SqlTextPolicy.Resolve(_policies)));
        var group = new object?[_groups.Length];
        var key = new object?[_axes.Length];
        if (group.Length == 0)
        {
            groups.Add(group, CreateCells());
        }

        await using var cursor = _source.Rows.GetAsyncEnumerator(token);
        while (await cursor.MoveNextAsync().ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            var row = cursor.Current;
            for (var i = 0; i < _groups.Length; i++)
            {
                group[i] = row[_groups[i]];
            }

            if (!groups.TryGetValue(group, out var cells))
            {
                limits.CheckBuffer(groups.Count + 1L);
                cells = CreateCells();
                groups.Add(group, cells);
                group = new object?[group.Length];
            }

            var selected = axes.Length == 1 ? axes[0].Read(row, limits)?.Key : Composite(row, key, axes, limits);
            if (selected is not null)
            {
                Accumulate(row, cells, selected, ref key, budget, inputs);
            }
        }

        return groups;
    }

    /// <summary>Updates every aggregate in the cell.</summary>
    /// <param name="row">Source row.</param>
    /// <param name="cells">Occupied cells in this group.</param>
    /// <param name="key">Category tuple.</param>
    /// <param name="scratch">Reusable composite buffer.</param>
    /// <param name="budget">Occupied cells across all groups.</param>
    /// <param name="inputs">Independent counters per measure.</param>
    private void Accumulate(Row row, Cells cells, object?[] key, ref object?[] scratch, SqlReductionBudget? budget, SqlReductionBudget?[]? inputs)
    {
        if (!cells.TryGetValue(key, out var measures))
        {
            budget?.Reserve();
            measures = (Payload[])_empty.Clone();
            cells.Add(key, measures);
            if (_axes.Length != 1)
            {
                scratch = new object?[key.Length];
            }
        }

        for (var i = 0; i < measures.Length; i++)
        {
            measures[i].Add(row, inputs?[i]);
        }
    }
}
