// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Text.RegularExpressions;
using Pair = ReactiveDB.SqlJoinPair;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Captures only preceding inputs for a dependent derived table.</summary>
/// <param name="correlation">Qualified parameter cells in the derived table.</param>
/// <param name="parent">Enclosing parameters, if any.</param>
internal sealed class SqlLateral(SqlCorrelation correlation, SqlCorrelation? parent)
{
    /// <summary>Updates the query-local cells before starting each inner scan.</summary>
    private readonly List<Action<Pair>> _assignments = [];

    /// <summary>Binds the left scope before right-hand names become visible.</summary>
    /// <param name="statement">Current join.</param>
    /// <param name="columns">Left accessors.</param>
    /// <exception cref="FormatException">Unsupported dependent join kind.</exception>
    internal void Bind(Match statement, Dictionary<string, Func<Pair, object?>> columns)
    {
        if (statement.Groups["kind"].Value.ToUpperInvariant() is "FULL" or "RIGHT" or "POSITIONAL" || statement.Groups["asof"].Success)
        {
            throw new FormatException("A dependent right input requires a cross, inner, left, semi or anti join.");
        }

        correlation.Bind(statement, columns, _assignments, parent);
    }

    /// <summary>Evaluates the right relation once for each left row.</summary>
    /// <param name="left">Left source.</param>
    /// <param name="right">Reusable right plan.</param>
    /// <param name="test">Bound ON predicate.</param>
    /// <param name="options">Join kind and shared columns.</param>
    /// <param name="token">Scan cancellation.</param>
    /// <returns>Joined stream.</returns>
    internal IAsyncEnumerable<Pair> Join(
        IAsyncEnumerable<object> left,
        IAsyncEnumerable<Row> right,
        SqlJoinTest test,
        (string Kind, string[] Shared, SqlTextPolicy[]? Policies) options,
        CancellationToken token)
    {
        Func<object, Row, Pair>? both = options.Kind == "ANTI" ? null : static (x, y) => new(x, y);
        Func<object, Pair>? missing = options.Kind is "LEFT" or "ANTI" ? static x => new(x, null) : null;
        var first = true;
        (Func<object, Row, bool>?, Func<object, Row, CancellationToken, ValueTask<bool>>?) predicate =
            test.Prepare is null && test.Left is null ? (Matches, null) : (null, MatchesAsync);
        return LateralJoinExtensions.Scan(left, Open, predicate, (both, missing, options.Kind == "SEMI"), token);

        IAsyncEnumerable<Row> Open(object row, CancellationToken _)
        {
            first = true;
            foreach (var assign in _assignments)
            {
                assign(new(row, null));
            }

            return right;
        }

        bool Matches(object row, Row candidate)
        {
            for (var index = 0; index < options.Shared.Length; index++)
            {
                var name = options.Shared[index];
                var policy = options.Policies?[index].Current;
                var value = SqlJoinKeys.Validate(SqlJoinLink.Read(row, name), policy);
                if (value is null || !SqlJoinKeys.Equal(value, SqlJoinKeys.Validate(candidate[name], policy), policy))
                {
                    return false;
                }
            }

            return test.Test(new(row, candidate)) == true;
        }

        async ValueTask<bool> MatchesAsync(object row, Row candidate, CancellationToken cancellationToken)
        {
            var pair = new Pair(row, candidate);
            if (first && test.Left is { } prepare)
            {
                await prepare(pair, cancellationToken).ConfigureAwait(false);
            }

            first = false;
            if (test.Prepare is { } evaluate)
            {
                await evaluate(pair, cancellationToken).ConfigureAwait(false);
            }

            return test.Test(pair) == true;
        }
    }
}
