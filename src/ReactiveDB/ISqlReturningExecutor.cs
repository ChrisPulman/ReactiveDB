// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Executes SQL mutations and sequence queries that return projected rows.</summary>
public interface ISqlReturningExecutor : ISqlExecutor
{
    /// <summary>Executes a mutation with RETURNING or a SELECT containing sequence calls.</summary>
    /// <param name="sql">Write statement with a RETURNING clause or sequence query.</param>
    /// <param name="cancellationToken">Cancellation before publication.</param>
    /// <returns>Projected query results, inserted or updated rows, or the original deleted rows. Transactions return staged values.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="sql"/> is null.</exception>
    /// <exception cref="FormatException">The statement lacks a RETURNING projection or a sequence query.</exception>
    ValueTask<IReadOnlyList<IReadOnlyDictionary<string, object?>>> ExecuteReturningAsync(string sql, CancellationToken cancellationToken);
}
