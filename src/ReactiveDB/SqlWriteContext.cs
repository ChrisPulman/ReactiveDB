// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Shares named inputs across a single write without changing the catalog.</summary>
/// <param name="Transaction">Owning transaction.</param>
/// <param name="Scope">Optional statement-local definitions.</param>
/// <param name="Input">Optional pre-bound insert source that replaces the statement's input query.</param>
internal readonly record struct SqlWriteContext(DatabaseTransaction Transaction, SqlScope? Scope, SqlWriteInput? Input = null)
{
    /// <summary>Binds an input query using this statement's definitions.</summary>
    /// <param name="sql">Input query.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <param name="positional">Whether this projection is consumed by position.</param>
    /// <returns>Captured input.</returns>
    internal SqlResult BindSql(string sql, CancellationToken token, bool positional = false) =>
        Input?.Value ?? (Scope is null ? Transaction.BindSql(sql, token, positional) : Scope.Input(sql, positional: positional));
}
