// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Native;

/// <summary>A statement that changes data and the part of ReactiveDB that runs it.</summary>
/// <param name="Sql">Statement as the user wrote it.</param>
/// <param name="Text">Statement as it runs.</param>
/// <param name="Executor">Database, connection or transaction.</param>
/// <param name="Kind">Whether it returns rows.</param>
internal sealed record NativeWrite(string Sql, string Text, ISqlReturningExecutor Executor, StatementKind Kind)
{
    /// <summary>Runs the statement.</summary>
    /// <param name="parameters">Parameter values, or null.</param>
    /// <param name="cancellationToken">Stops the statement before it commits.</param>
    /// <returns>Its outcome.</returns>
    internal async ValueTask<StatementResult> RunAsync(IReadOnlyDictionary<string, object?>? parameters, CancellationToken cancellationToken)
    {
        var bound = parameters is null ? null : SqlMarkers.Bind(Text, parameters);
        if (Kind is not StatementKind.Returning)
        {
            return new(Sql, null, await ExecuteAsync(bound, Executor, cancellationToken).ConfigureAwait(false));
        }

        var returning = new ReturningExecutor(Executor);
        _ = await ExecuteAsync(bound, returning, cancellationToken).ConfigureAwait(false);
        var changes = !NativeStatement.StartsWith(Text, "SELECT");
        return new(Sql, ResultSet.FromNamed(returning.Rows.ToAsyncEnumerable(), cancellationToken), changes ? returning.Rows.Count : 0);
    }

    /// <summary>Runs the text with or without parameters.</summary>
    /// <param name="bound">Bound statement, or null when it has no parameters.</param>
    /// <param name="executor">Part of ReactiveDB that runs it.</param>
    /// <param name="cancellationToken">Stops the statement.</param>
    /// <returns>The number of changed rows.</returns>
    private ValueTask<long> ExecuteAsync(BoundSqlParameters? bound, ISqlExecutor executor, CancellationToken cancellationToken) =>
        bound is null ? executor.ExecuteSqlAsync(Text, cancellationToken) : bound.ExecuteAsync(executor, cancellationToken);
}
