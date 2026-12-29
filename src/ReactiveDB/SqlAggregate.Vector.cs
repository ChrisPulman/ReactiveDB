// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Lowers eligible table aggregates onto the vector batch kernels.</summary>
internal sealed partial class SqlAggregate<T>
{
    /// <summary>Lowered scan, filter and accumulation, when eligible.</summary>
    private SqlVectorizedPlan? _vectorized;

    /// <summary>Lowers a direct table scan whose filter and reductions the batch kernels support.</summary>
    /// <param name="layout">Scanned table layout whose records are the input rows, or null for other sources.</param>
    /// <param name="filter">WHERE clause, or empty.</param>
    /// <param name="columns">Bindings used for the row engine's filter.</param>
    /// <returns>The lowered plan, or null to keep the row engine.</returns>
    /// <remarks>Eligible: direct INTEGER, BIGINT, DOUBLE and ordinal text grouping columns, no grouping sets, and supported COUNT(*),
    /// COUNT/SUM/AVG/MIN/MAX, integer dispersion and regression, or integral, DOUBLE and text COUNT DISTINCT reductions
    /// with supported aggregate FILTER predicates. HAVING, output expressions and ordering still run on
    /// the completed groups exactly as on the row engine.</remarks>
    internal SqlVectorizedPlan? Vectorize(SqlLayout? layout, string filter, Dictionary<string, Func<T, object?>> columns)
    {
        if (layout is null || !SqlVectorization.Enabled || _sets is not null
            || (SqlStatementLimits.Active.QueryMemoryBytes < long.MaxValue && (_keys.Count != 0 || _items.Exists(static item => item.BuffersInputs))))
        {
            return null;
        }

        var plan = new SqlVectorizedPlan(layout, SqlVectorization.Mode);
        Func<string, object?> lookup = name => columns.TryGetValue(name, out var read) ? read : null;
        if (!LowerItems(plan, lookup) || (filter.Length != 0 && !plan.Filter(filter, lookup)))
        {
            return null;
        }

        plan.Parallelize(SqlStatementLimits.Active);
        _vectorized = plan;
        return plan;
    }

    /// <summary>Adds the grouping key and every reduction to a lowered plan.</summary>
    /// <param name="plan">Plan being lowered.</param>
    /// <param name="lookup">Source reader lookup for aggregate predicates.</param>
    /// <returns>Whether the key and every reduction are supported.</returns>
    private bool LowerItems(SqlVectorizedPlan plan, Func<string, object?> lookup)
    {
        foreach (var key in _keys)
        {
            if (!plan.Group(key))
            {
                return false;
            }
        }

        foreach (var item in _items)
        {
            if (item.Terms is not null && SqlPairedStats.IsWeighted(item.Operation))
            {
                return false;
            }

            var rows = ReferenceEquals(item.Read, Binder.AllRows);
            var lowered = item.FilterSql is { } predicate
                ? plan.FilteredItem(item.Operation, (item.Read, item.Second), rows, item.Distinct, predicate, lookup)
                : plan.Item(item.Operation, (item.Read, item.Second), rows, item.Distinct);
            if (!lowered)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Runs the lowered plan and publishes its groups through HAVING and the select list.</summary>
    /// <param name="plan">Lowered plan.</param>
    /// <param name="source">Table records.</param>
    /// <param name="sink">Optional consumer of each completed output.</param>
    /// <param name="token">Cancels the scan.</param>
    /// <returns>Completed groups.</returns>
    private async ValueTask<List<Dictionary<string, object?>>> ReduceVectorAsync(
        SqlVectorizedPlan plan,
        IAsyncEnumerable<T> source,
        Action<Dictionary<string, object?>>? sink,
        CancellationToken token)
    {
        var records = (IAsyncEnumerable<SqlRecord>)source;
        var groups = plan.Workers > 1
            ? await plan.ExecuteParallelAsync(records, token).ConfigureAwait(false)
            : await plan.ExecuteAsync(records, token).ConfigureAwait(false);
        var results = new List<Dictionary<string, object?>>(sink is null ? groups.Count : 0);
        foreach (var values in groups)
        {
            token.ThrowIfCancellationRequested();
            await Publish(values, results, sink, token).ConfigureAwait(false);
        }

        return results;
    }
}
