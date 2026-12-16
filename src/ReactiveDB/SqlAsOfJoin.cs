// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Pair = ReactiveDB.SqlJoinPair;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Adapts SQL columns and outer projections to the ordered join engine.</summary>
internal static class SqlAsOfJoin
{
    /// <summary>SQL comparison across compatible input types.</summary>
    private static readonly IComparer<object?> Order = Comparer<object?>.Create(SqlComparison.Values);

    /// <summary>Binds one nearest-match stage.</summary>
    /// <param name="left">Probe stream.</param>
    /// <param name="right">Indexed rows.</param>
    /// <param name="schema">Bound columns.</param>
    /// <param name="options">Shared names, ON condition and join modifier.</param>
    /// <param name="outer">Enclosing row bindings.</param>
    /// <param name="token">Scan cancellation.</param>
    /// <returns>Matched and preserved rows.</returns>
    internal static IAsyncEnumerable<Pair> Bind(
        IAsyncEnumerable<object> left,
        IAsyncEnumerable<Row> right,
        SqlJoinSchema schema,
        (string[] Shared, string Condition, string Kind) options,
        SqlCorrelation? outer,
        CancellationToken token)
    {
        var condition = new SqlAsOfCondition(schema);
        condition.Bind(options.Shared, options.Condition, outer);
        Func<object, Pair>? leftOnly = options.Kind is "LEFT" or "FULL" or "ANTI" ? static row => new(row, null) : null;
        Func<Row, Pair>? rightOnly = options.Kind is "RIGHT" or "FULL" ? static row => new(null, row) : null;
        var rows = left.AsOfJoin(
            right,
            row => condition.Key(new(row, null)),
            row => condition.Key(new(null, row)),
            condition.Match,
            (static (x, y) => new Pair(x, y), leftOnly, rightOnly),
            (condition, Order),
            token);
        return options.Kind == "ANTI" ? rows.Where(static pair => pair.Right is null) : rows;
    }
}
