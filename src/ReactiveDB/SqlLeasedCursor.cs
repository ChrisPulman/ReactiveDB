// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Reads one statement with a lease of the shared budget. The first step waits for the lease before the statement does any work.</summary>
/// <param name="rows">Bound rows.</param>
/// <param name="limit">Captured limits with a shared budget.</param>
/// <param name="statement">Statement cancellation.</param>
/// <param name="enumeration">Enumeration cancellation.</param>
internal sealed class SqlLeasedCursor(IAsyncEnumerable<Row> rows, SqlStatementLimits limit, CancellationToken statement, CancellationToken enumeration) : IAsyncEnumerator<Row>
{
    /// <summary>Flow of the reader, entered by the first step.</summary>
    private MemoryFlow? _flow;

    /// <summary>Account that holds the lease.</summary>
    private SqlQueryResources? _account;

    /// <summary>Bound enumerator, opened after the lease was granted.</summary>
    private IAsyncEnumerator<Row>? _inner;

    /// <inheritdoc/>
    public Row Current => _inner!.Current;

    /// <inheritdoc/>
    public ValueTask<bool> MoveNextAsync()
    {
        _flow ??= MemoryFlow.Enter();
        return StepAsync(_flow);
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        _flow?.Close();
        using var account = _account;
        if (_inner is null)
        {
            return;
        }

        using var scope = new SqlStatementLimits.Scope(limit);
        using var registration = new SqlStatementLimits.AccountScope(account);
        await _inner.DisposeAsync().ConfigureAwait(false);
    }

    /// <summary>Obtains the lease once, then advances the statement.</summary>
    /// <param name="flow">Flow of the reader.</param>
    /// <returns>Whether a row is available.</returns>
    private async ValueTask<bool> StepAsync(MemoryFlow flow)
    {
        using var scope = new SqlStatementLimits.Scope(limit);
        if (_account is null)
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(statement, enumeration);
            _account = await limit.LeaseAccountAsync(linked.Token).ConfigureAwait(false);
            flow.Use(_account.Lease!);
        }

        using var registration = new SqlStatementLimits.AccountScope(_account);
        _inner ??= rows.GetAsyncEnumerator(enumeration);
        return await _inner.MoveNextAsync().ConfigureAwait(false);
    }
}
