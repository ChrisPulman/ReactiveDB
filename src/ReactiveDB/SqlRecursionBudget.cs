// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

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

    /// <summary>Charges one candidate, including anchors in generation zero.</summary>
    /// <param name="names">Bound column layout.</param>
    /// <param name="row">Candidate before admission.</param>
    /// <param name="iteration">Recursive generation.</param>
    /// <param name="token">Enumeration cancellation.</param>
    /// <exception cref="InvalidOperationException">A recursive query limit was exceeded.</exception>
    internal void Charge(string[] names, IReadOnlyDictionary<string, object?> row, long iteration, CancellationToken token)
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

        _bytes += SqlRecursiveSize.Measure(names, row, _limits.Bytes - _bytes, token);
    }
}
