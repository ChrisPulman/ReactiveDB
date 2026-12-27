// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Stages one ordinary recursive member's rows with a barrier between generations.</summary>
/// <param name="resources">Shared statement account.</param>
/// <param name="seed">Bound output column names and collations.</param>
/// <param name="all">Whether duplicates are retained.</param>
/// <param name="working">Stable stream handle bound into the step.</param>
/// <param name="token">Execution cancellation.</param>
internal sealed class SqlRecursiveSpillState(SqlQueryResources resources, SqlResult seed, bool all, SqlRecursiveSource working, CancellationToken token) : ISqlRecursiveState
{
    /// <summary>Global distinct history for UNION.</summary>
    private readonly SqlSpillKeyCounts? _seen = all ? null : new(resources, new SqlKeyComparer(seed.Origin!.Collations), token);

    /// <summary>Generation visible to the step.</summary>
    private SqlRecursiveSpillBuffer? _current;

    /// <summary>Rows accepted while the preceding generation is still readable.</summary>
    private SqlRecursiveSpillBuffer _next = new(resources, seed.Names);

    /// <inheritdoc/>
    public void Dispose()
    {
        _current?.Dispose();
        _next.Dispose();
        _seen?.Dispose();
    }

    /// <inheritdoc/>
    public bool Accept(Row row, SqlRecursionBudget budget, long bytes)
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

    /// <inheritdoc/>
    public ValueTask<bool> AdvanceAsync(SqlRecursionBudget budget)
    {
        _current?.Dispose();
        _current = _next;
        working.Rows = _next;
        _next = new(resources, seed.Names);
        return new(_current.Count != 0);
    }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public IAsyncEnumerable<Row> ReadFinal() => AsyncEnumerable.Empty<Row>();
}
