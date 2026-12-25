// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.UI.Data;

/// <summary>Reads catalog and page queries as they arrive.</summary>
internal static class ProviderRows
{
    /// <summary>Lets a query be stopped at any row, because it only reads.</summary>
    private static readonly Func<ValueTask<bool>> CanStop = static () => ValueTask.FromResult(true);

    /// <summary>Reads positional rows of the first result.</summary>
    /// <param name="connection">Open connection.</param>
    /// <param name="sql">Query.</param>
    /// <param name="parameters">Values by name, or null.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>Values in column order.</returns>
    internal static async IAsyncEnumerable<object?[]> ReadAsync(
        ProviderConnection connection,
        string sql,
        IReadOnlyDictionary<string, object?>? parameters,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var reader = await connection.ReadAsync(sql, parameters, CanStop, cancellationToken).ConfigureAwait(false);
        await using var owned = reader.ConfigureAwait(false);
        while (await reader.ReadAsync().ConfigureAwait(false))
        {
            yield return reader.Values();
        }
    }

    /// <summary>Reads named rows of the first result.</summary>
    /// <param name="connection">Open connection.</param>
    /// <param name="sql">Query.</param>
    /// <param name="parameters">Values by name, or null.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>Values by column name without regard to case. The first of several equal names is kept.</returns>
    internal static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadNamedAsync(
        ProviderConnection connection,
        string sql,
        IReadOnlyDictionary<string, object?>? parameters,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var reader = await connection.ReadAsync(sql, parameters, CanStop, cancellationToken).ConfigureAwait(false);
        await using var owned = reader.ConfigureAwait(false);
        var names = reader.Names();
        while (await reader.ReadAsync().ConfigureAwait(false))
        {
            var values = reader.Values();
            var row = new Dictionary<string, object?>(names.Length, StringComparer.OrdinalIgnoreCase);
            for (var index = 0; index < names.Length; index++)
            {
                _ = row.TryAdd(names[index], values[index]);
            }

            yield return row;
        }
    }
}
