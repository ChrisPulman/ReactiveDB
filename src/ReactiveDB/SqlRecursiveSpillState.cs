// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Stages one ordinary recursive member's rows with a barrier between generations.</summary>
/// <param name="resources">Shared statement account.</param>
/// <param name="seed">Bound output column names and collations.</param>
/// <param name="all">Whether duplicates are retained.</param>
/// <param name="working">Stable stream handle bound into the step.</param>
/// <param name="token">Execution cancellation.</param>
internal sealed class SqlRecursiveSpillState(SqlQueryResources resources, SqlResult seed, bool all, SqlRecursiveSpillState.WorkingRows working, CancellationToken token) : IDisposable
{
    /// <summary>Global distinct history for UNION.</summary>
    private readonly SqlSpillKeyCounts? _seen = all ? null : new(resources, new SqlKeyComparer(seed.Origin!.Collations), token);

    /// <summary>Rows accepted while the preceding generation is still readable.</summary>
    private SqlRecursiveSpillBuffer _next = new(resources, seed.Names);

    /// <inheritdoc/>
    public void Dispose()
    {
        working.Buffer?.Dispose();
        working.Buffer = null;
        _next.Dispose();
        _seen?.Dispose();
    }

    /// <summary>Applies distinct admission and stages the accepted candidate before yielding it.</summary>
    /// <param name="row">Already charged candidate.</param>
    /// <param name="budget">Shared logical limits.</param>
    /// <returns>Whether to stream this candidate.</returns>
    internal bool Accept(Row row, SqlRecursionBudget budget)
    {
        if (_seen is { } seen)
        {
            var names = seed.Names;
            var key = new object?[names.Length];
            for (var index = 0; index < names.Length; index++)
            {
                key[index] = row[names[index]];
            }

            var previous = seen.Get(key);
            if (previous != SqlSpillKeyCounts.Missing)
            {
                return false;
            }

            budget.Admit();
            seen.Set(key, previous, 1);
        }

        budget.Stage();
        _next.Add(row, token);
        return true;
    }

    /// <summary>Disposes the previous working generation and exposes its successor.</summary>
    /// <returns>Whether the successor has work.</returns>
    internal bool Advance()
    {
        working.Buffer?.Dispose();
        working.Buffer = _next;
        _next = new(resources, seed.Names);
        return working.Buffer.Count != 0;
    }

    /// <summary>Connects a bound step to the current completed generation.</summary>
    internal sealed class WorkingRows : IAsyncEnumerable<Row>
    {
        /// <summary>Gets or sets the generation visible to step queries.</summary>
        internal SqlRecursiveSpillBuffer? Buffer { get; set; }

        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public IAsyncEnumerator<Row> GetAsyncEnumerator(CancellationToken cancellationToken = default) =>
            Buffer!.GetAsyncEnumerator(cancellationToken);
    }
}
