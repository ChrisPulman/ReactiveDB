// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Native;

/// <summary>Collects the rows returned by a write whose parameters are bound by the database.</summary>
/// <param name="executor">Database or connection.</param>
internal sealed class ReturningExecutor(ISqlReturningExecutor executor) : ISqlExecutor
{
    /// <summary>Gets the returned rows.</summary>
    internal IReadOnlyList<IReadOnlyDictionary<string, object?>> Rows { get; private set; } = [];

    /// <inheritdoc/>
    public async ValueTask<long> ExecuteSqlAsync(string sql, CancellationToken cancellationToken)
    {
        Rows = await executor.ExecuteReturningAsync(sql, cancellationToken).ConfigureAwait(false);
        return Rows.Count;
    }
}
