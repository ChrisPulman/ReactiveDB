// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Data;
using System.Data.Common;

namespace ReactiveDB;

/// <summary>Executes parameterized commands within one owned connection scope.</summary>
public sealed partial class RelationalSession
{
    /// <summary>Streams detached rows from each result set of a parameterized query.</summary>
    /// <param name="configure">Configures the provider command.</param>
    /// <param name="parameters">Parameter names and values; null values become database null.</param>
    /// <param name="cancellationToken">Cancellation checked during execution and enumeration.</param>
    /// <returns>Rows with result-set and row indices, unique case-insensitive names and CLR null values.</returns>
    /// <exception cref="ArgumentNullException">The command configuration is null.</exception>
    /// <exception cref="InvalidOperationException">The session is unavailable or a result set contains duplicate names.</exception>
    public IAsyncEnumerable<RelationalResult<IReadOnlyDictionary<string, object?>>> QueryMultipleAsync(
        Action<DbCommand> configure,
        IReadOnlyDictionary<string, object?>? parameters,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(configure);
        return StreamResultsAsync<IReadOnlyDictionary<string, object?>>(configure, parameters, null, cancellationToken);
    }

    /// <summary>Streams projected rows from each result set of a parameterized query.</summary>
    /// <typeparam name="T">Projected result type.</typeparam>
    /// <param name="configure">Configures the provider command.</param>
    /// <param name="parameters">Parameter names and values; null values become database null.</param>
    /// <param name="project">Copies the current record into a result before the next read, given its result-set index.</param>
    /// <param name="cancellationToken">Cancellation checked during execution and enumeration.</param>
    /// <returns>Projected rows with result-set and row indices.</returns>
    /// <exception cref="ArgumentNullException">The command configuration or projection is null.</exception>
    /// <exception cref="InvalidOperationException">The session is unavailable.</exception>
    public IAsyncEnumerable<RelationalResult<T>> QueryMultipleAsync<T>(
        Action<DbCommand> configure,
        IReadOnlyDictionary<string, object?>? parameters,
        Func<int, IDataRecord, T> project,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(configure);
        ArgumentNullException.ThrowIfNull(project);
        return StreamResultsAsync(configure, parameters, project, cancellationToken);
    }
}
