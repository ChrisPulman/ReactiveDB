// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using System.Data.Common;
using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Streams multiple result sets using an operation-scoped connection.</summary>
public sealed partial class RelationalDatabase
{
    /// <summary>Streams detached rows from all result sets of a parameterized query.</summary>
    /// <param name="configure">Sets the provider command text and options.</param>
    /// <param name="parameters">Optional parameter names and values.</param>
    /// <param name="cancellationToken">Cancels opening, execution or enumeration.</param>
    /// <returns>Rows with zero-based result and row indexes.</returns>
    /// <exception cref="ArgumentNullException">The command configuration callback is null.</exception>
    /// <exception cref="InvalidOperationException">A result set has ambiguous column names.</exception>
    public IAsyncEnumerable<RelationalResult<IReadOnlyDictionary<string, object?>>> QueryMultipleAsync(
        Action<DbCommand> configure,
        IReadOnlyDictionary<string, object?>? parameters,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(configure);
        return StreamMultipleAsync(configure, parameters, cancellationToken);
    }

    /// <summary>Streams projected rows from all result sets of a parameterized query.</summary>
    /// <typeparam name="T">Projected value type.</typeparam>
    /// <param name="configure">Sets the provider command text and options.</param>
    /// <param name="parameters">Optional parameter names and values.</param>
    /// <param name="project">Projects the current record using its result-set index.</param>
    /// <param name="cancellationToken">Cancels opening, execution or enumeration.</param>
    /// <returns>Projected rows with zero-based result and row indexes.</returns>
    /// <exception cref="ArgumentNullException">The command configuration or projector is null.</exception>
    public IAsyncEnumerable<RelationalResult<T>> QueryMultipleAsync<T>(
        Action<DbCommand> configure,
        IReadOnlyDictionary<string, object?>? parameters,
        Func<int, IDataRecord, T> project,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(configure);
        ArgumentNullException.ThrowIfNull(project);
        return StreamMultipleAsync(configure, parameters, project, cancellationToken);
    }

    /// <summary>Streams detached result-set rows while owning the connection.</summary>
    /// <param name="configure">Command configuration callback.</param>
    /// <param name="parameters">Optional parameter values.</param>
    /// <param name="cancellationToken">Enumeration cancellation.</param>
    /// <returns>Detached rows with their indexes.</returns>
    private async IAsyncEnumerable<RelationalResult<IReadOnlyDictionary<string, object?>>> StreamMultipleAsync(
        Action<DbCommand> configure,
        IReadOnlyDictionary<string, object?>? parameters,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var connection = CreateConnection();
        await OpenConnectionAsync(connection, cancellationToken).ConfigureAwait(false);
        var session = new RelationalSession(connection, null);
        try
        {
            await foreach (var row in session.QueryMultipleAsync(configure, parameters, cancellationToken).ConfigureAwait(false))
            {
                yield return row;
            }
        }
        finally
        {
            _ = await session.CloseAsync().ConfigureAwait(false);
        }
    }

    /// <summary>Streams projected result-set rows while owning the connection.</summary>
    /// <typeparam name="T">Projected value type.</typeparam>
    /// <param name="configure">Command configuration callback.</param>
    /// <param name="parameters">Optional parameter values.</param>
    /// <param name="project">Record projection callback.</param>
    /// <param name="cancellationToken">Enumeration cancellation.</param>
    /// <returns>Projected rows with their indexes.</returns>
    private async IAsyncEnumerable<RelationalResult<T>> StreamMultipleAsync<T>(
        Action<DbCommand> configure,
        IReadOnlyDictionary<string, object?>? parameters,
        Func<int, IDataRecord, T> project,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await using var connection = CreateConnection();
        await OpenConnectionAsync(connection, cancellationToken).ConfigureAwait(false);
        var session = new RelationalSession(connection, null);
        try
        {
            await foreach (var row in session.QueryMultipleAsync(configure, parameters, project, cancellationToken).ConfigureAwait(false))
            {
                yield return row;
            }
        }
        finally
        {
            _ = await session.CloseAsync().ConfigureAwait(false);
        }
    }
}
