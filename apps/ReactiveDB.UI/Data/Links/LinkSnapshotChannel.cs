// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB.UI.Data.Links;

/// <summary>Feeds one pushed snapshot through the ordinary result presentation pipeline.</summary>
/// <param name="observation">Already materialized remote rows.</param>
/// <param name="columns">Declared server column names and SQL types.</param>
internal sealed class LinkSnapshotChannel(QueryObservation observation, IReadOnlyList<SharedColumn> columns) : IQueryChannel
{
    /// <inheritdoc/>
    public bool InTransaction => false;

    /// <inheritdoc/>
    public async IAsyncEnumerable<StatementResult> ExecuteAsync(string sql, ExecutionOptions options, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        yield return CreateResult(sql, observation, columns, cancellationToken);
        await Task.CompletedTask.ConfigureAwait(false);
    }

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    /// <summary>Preserves known column names even when a pushed snapshot contains no rows.</summary>
    /// <param name="sql">Operation name.</param>
    /// <param name="snapshot">Pushed rows.</param>
    /// <param name="columns">Declared names and SQL types.</param>
    /// <param name="cancellationToken">Stops reading.</param>
    /// <returns>A result whose scalar values match the declared SQL types.</returns>
    internal static StatementResult CreateResult(string sql, QueryObservation snapshot, IReadOnlyList<SharedColumn> columns, CancellationToken cancellationToken)
    {
        var names = new string[columns.Count];
        var types = new Dictionary<string, string>(columns.Count, StringComparer.Ordinal);
        for (var index = 0; index < columns.Count; index++)
        {
            var column = columns[index];
            names[index] = column.Name;
            types[column.Name] = column.Type;
        }

        var result = ResultSet.FromNamed(ReadAsync(snapshot, types, cancellationToken), cancellationToken);
        result.Columns.Set(names);
        return new(sql, result, 0);
    }

    /// <summary>Restores types using the same column metadata as ordinary link responses.</summary>
    /// <param name="snapshot">Pushed rows.</param>
    /// <param name="types">SQL types by name.</param>
    /// <param name="cancellationToken">Stops reading.</param>
    /// <returns>Restored named rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadAsync(
        QueryObservation snapshot,
        Dictionary<string, string> types,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        foreach (var row in snapshot.Rows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var restored = new Dictionary<string, object?>(row.Count, StringComparer.Ordinal);
            foreach (var (name, value) in row)
            {
                restored[name] = LinkColumns.Restore(value, types.GetValueOrDefault(name));
            }

            yield return restored;
        }

        await Task.CompletedTask.ConfigureAwait(false);
    }
}
