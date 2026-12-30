// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;
using System.Runtime.CompilerServices;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Immutable typed values for a prepared statement, safe for concurrent reuse.</summary>
[System.Diagnostics.DebuggerDisplay("{_sql}")]
public sealed class BoundSqlParameters
{
    /// <summary>Execution context local typed bindings.</summary>
    private static readonly AsyncLocal<object?[]?> Current = new();

    /// <summary>Template before rewriting parameters.</summary>
    private readonly string _source;

    /// <summary>Canonical SQL with positional placeholders.</summary>
    private readonly string _sql;

    /// <summary>Private immutable scalar array.</summary>
    private readonly object?[] _values;

    /// <summary>Initializes a new instance of the <see cref="BoundSqlParameters"/> class.</summary>
    /// <param name="source">Original SQL.</param>
    /// <param name="sql">Canonical SQL.</param>
    /// <param name="values">Owned binding array.</param>
    internal BoundSqlParameters(string source, string sql, object?[] values)
    {
        _source = source;
        _sql = sql;
        _values = values;
    }

    /// <summary>Queries a pinned catalog using this binding.</summary>
    /// <param name="snapshot">Catalog snapshot.</param>
    /// <returns>Bound result stream.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IAsyncEnumerable<Row> Query(DatabaseSnapshot snapshot) => Query(snapshot, CancellationToken.None);

    /// <summary>Queries a pinned catalog using this binding.</summary>
    /// <param name="snapshot">Catalog snapshot.</param>
    /// <param name="cancellationToken">Enumeration cancellation.</param>
    /// <returns>Bound result rows.</returns>
    public IAsyncEnumerable<Row> Query(DatabaseSnapshot snapshot, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return MemoryFlowRows.Wrap(QueryCore(snapshot.QuerySql, cancellationToken), snapshot.RandomState.MemoryBudget);
    }

    /// <summary>Queries the staged catalog using this binding.</summary>
    /// <param name="transaction">Transaction catalog.</param>
    /// <returns>Bound result stream.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IAsyncEnumerable<Row> Query(DatabaseTransaction transaction) => Query(transaction, CancellationToken.None);

    /// <summary>Queries the staged catalog using this binding.</summary>
    /// <param name="transaction">Transaction catalog.</param>
    /// <param name="cancellationToken">Enumeration cancellation.</param>
    /// <returns>Bound result rows.</returns>
    public IAsyncEnumerable<Row> Query(DatabaseTransaction transaction, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(transaction);
        return MemoryFlowRows.Wrap(QueryCore(transaction.QuerySql, cancellationToken), transaction.Basis.RandomState.MemoryBudget);
    }

    /// <summary>Executes a parameterized write.</summary>
    /// <param name="executor">Database or transaction writer.</param>
    /// <returns>Affected row count.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask<long> ExecuteAsync(ISqlExecutor executor) => ExecuteAsync(executor, CancellationToken.None);

    /// <summary>Executes a parameterized write.</summary>
    /// <param name="executor">Database or transaction writer.</param>
    /// <param name="cancellationToken">Write cancellation.</param>
    /// <returns>Affected row count.</returns>
    public async ValueTask<long> ExecuteAsync(ISqlExecutor executor, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(executor);
        var previous = Current.Value;
        Current.Value = _values;
        try
        {
            return await executor.ExecuteSqlAsync(_sql, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            SqlDiagnostic.Rebase(error, _source);
            throw;
        }
        finally
        {
            Current.Value = previous;
        }
    }

    /// <summary>Resolves a typed literal in the active execution context.</summary>
    /// <param name="spelling">Canonical positional token.</param>
    /// <returns>Bound scalar.</returns>
    /// <exception cref="FormatException">No active value matches this token.</exception>
    internal static object? Resolve(ReadOnlySpan<char> spelling)
    {
        var values = Current.Value;
        if (values is null || !int.TryParse(spelling[1..], NumberStyles.None, CultureInfo.InvariantCulture, out var index) || index < 1 || index > values.Length)
        {
            throw new FormatException("An SQL parameter has no active typed binding.");
        }

        return values[index - 1];
    }

    /// <summary>Executes a prepared mutation against the current staged tables.</summary>
    /// <param name="transaction">Active writer.</param>
    /// <param name="output">Optional RETURNING destination.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Affected row count.</returns>
    internal async ValueTask<long> ExecutePreparedAsync(DatabaseTransaction transaction, List<Row>? output, CancellationToken token)
    {
        var previous = Current.Value;
        Current.Value = _values;
        try
        {
            return await transaction.ExecuteCoreAsync(_sql, output, token).ConfigureAwait(false);
        }
        catch (Exception error)
        {
            SqlDiagnostic.Rebase(error, _source);
            throw;
        }
        finally
        {
            Current.Value = previous;
        }
    }

    /// <summary>Keeps typed bindings scoped through lazy asynchronous enumeration.</summary>
    /// <param name="query">Catalog query delegate.</param>
    /// <param name="cancellationToken">Enumeration cancellation.</param>
    /// <returns>Result stream.</returns>
    internal async IAsyncEnumerable<Row> QueryCore(Func<string, CancellationToken, IAsyncEnumerable<Row>> query, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        IAsyncEnumerator<Row> enumerator;
        var previous = Current.Value;
        Current.Value = _values;
        try
        {
            enumerator = query(_sql, cancellationToken).GetAsyncEnumerator(cancellationToken);
        }
        catch (Exception error)
        {
            SqlDiagnostic.Rebase(error, _source);
            throw;
        }
        finally
        {
            Current.Value = previous;
        }

        try
        {
            while (await MoveNextAsync(enumerator).ConfigureAwait(false))
            {
                yield return enumerator.Current;
            }
        }
        finally
        {
            previous = Current.Value;
            Current.Value = _values;
            try
            {
                await enumerator.DisposeAsync().ConfigureAwait(false);
            }
            finally
            {
                Current.Value = previous;
            }
        }
    }

    /// <summary>Restores the binding for each step without exposing it to the consumer.</summary>
    /// <param name="enumerator">Bound catalog stream.</param>
    /// <returns>Whether a row was produced.</returns>
    private async ValueTask<bool> MoveNextAsync(IAsyncEnumerator<Row> enumerator)
    {
        var previous = Current.Value;
        Current.Value = _values;
        try
        {
            return await enumerator.MoveNextAsync().ConfigureAwait(false);
        }
        catch (Exception error)
        {
            SqlDiagnostic.Rebase(error, _source);
            throw;
        }
        finally
        {
            Current.Value = previous;
        }
    }
}
