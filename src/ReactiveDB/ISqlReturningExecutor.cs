// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Executes SQL mutations that can also return projected rows.</summary>
public interface ISqlReturningExecutor : ISqlExecutor
{
    /// <summary>Executes one INSERT, UPDATE or DELETE with a RETURNING projection.</summary>
    /// <param name="sql">Statement including its RETURNING clause.</param>
    /// <param name="cancellationToken">Cancellation before publication.</param>
    /// <returns>Inserted or updated rows, or the original deleted rows. Transactions return staged values.</returns>
    /// <exception cref="FormatException">The statement lacks a RETURNING projection.</exception>
    ValueTask<IReadOnlyList<IReadOnlyDictionary<string, object?>>> ExecuteReturningAsync(string sql, CancellationToken cancellationToken);
}
