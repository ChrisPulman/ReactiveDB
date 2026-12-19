// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Executes SQL changes in a database or an existing transaction.</summary>
public interface ISqlExecutor
{
    /// <summary>Executes a single SQL write statement.</summary>
    /// <param name="sql">Statement to execute.</param>
    /// <param name="cancellationToken">Cancellation for this operation.</param>
    /// <returns>The affected row count.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="sql"/> is null.</exception>
    ValueTask<long> ExecuteSqlAsync(string sql, CancellationToken cancellationToken);
}
