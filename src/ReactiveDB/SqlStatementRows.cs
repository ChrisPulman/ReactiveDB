// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Rebinds statement values independently for each execution.</summary>
/// <param name="first">Initially bound rows.</param>
/// <param name="create">Creates subsequent executions.</param>
internal sealed class SqlStatementRows(IAsyncEnumerable<Row> first, Func<IAsyncEnumerable<Row>> create) : IAsyncEnumerable<Row>
{
    /// <summary>Initial execution, claimed once.</summary>
    private IAsyncEnumerable<Row>? _first = first;

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public IAsyncEnumerator<Row> GetAsyncEnumerator(CancellationToken cancellationToken) =>
        (Interlocked.Exchange(ref _first, null) ?? create()).GetAsyncEnumerator(cancellationToken);

    /// <summary>Preserves deferred schema discovery while renewing statement bindings.</summary>
    /// <param name="result">Initial relation.</param>
    /// <param name="create">Creates a new statement relation.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Reusable relation.</returns>
    internal static SqlResult Bind(SqlResult result, Func<SqlResult> create, CancellationToken token)
    {
        if (result.Rows is SqlDeferred pending)
        {
            var first = (SqlDeferred?)pending;
            return new SqlDeferred(
                async cancellation =>
            {
                var current = Interlocked.Exchange(ref first, null) ?? (SqlDeferred)create().Rows;
                return await current.ResolveAsync(cancellation).ConfigureAwait(false);
            },
                token).Result;
        }

        return result with { Rows = new SqlStatementRows(result.Rows, () => create().Rows) };
    }
}
