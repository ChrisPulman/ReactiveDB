// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Data.Native;

/// <summary>Turns the rows of a query into results. Memory is not trimmed while they are read.</summary>
internal static class NativeRows
{
    /// <summary>Creates the outcome of a query.</summary>
    /// <param name="sql">Statement as the user wrote it.</param>
    /// <param name="rows">Named rows, read lazily.</param>
    /// <param name="cancellationToken">Stops reading.</param>
    /// <param name="describe">Runs the statement that describes the query, or null when nothing can. Rows carry the names of the columns, so a query without rows needs it.</param>
    /// <returns>The outcome.</returns>
    internal static StatementResult Create(
        string sql,
        IAsyncEnumerable<IReadOnlyDictionary<string, object?>> rows,
        CancellationToken cancellationToken,
        Func<IAsyncEnumerable<IReadOnlyDictionary<string, object?>>>? describe = null)
    {
        var result = ResultSet.FromNamed(rows, cancellationToken);
        return new(sql, result with { Rows = ReadAsync(result, describe, cancellationToken) }, 0);
    }

    /// <summary>Creates the statement that describes the columns of a query.</summary>
    /// <param name="sql">Query without parameters.</param>
    /// <returns>The statement.</returns>
    internal static string Description(string sql) => $"DESCRIBE {sql}";

    /// <summary>Marks a query as running while its rows are read.</summary>
    /// <param name="result">Rows.</param>
    /// <param name="describe">Describes the query, or null.</param>
    /// <param name="cancellationToken">Stops reading.</param>
    /// <returns>The same rows.</returns>
    private static async IAsyncEnumerable<object?[]> ReadAsync(
        ResultSet result,
        Func<IAsyncEnumerable<IReadOnlyDictionary<string, object?>>>? describe,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using var running = MemoryTrim.Shared.BeginQuery();
        await foreach (var row in result.Rows.WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            yield return row;
        }

        if (describe is not null && result.Columns.Current.Length == 0)
        {
            result.Columns.Set(await NamesAsync(describe, cancellationToken).ConfigureAwait(false));
        }
    }

    /// <summary>Reads the names of the columns from the description of a query.</summary>
    /// <param name="describe">Describes the query.</param>
    /// <param name="cancellationToken">Stops reading.</param>
    /// <returns>The names, or none when the query cannot be described.</returns>
    private static async ValueTask<string[]> NamesAsync(Func<IAsyncEnumerable<IReadOnlyDictionary<string, object?>>> describe, CancellationToken cancellationToken)
    {
        const string column = "column_name";
        var names = new List<string>();
        try
        {
            await foreach (var row in describe().WithCancellation(cancellationToken).ConfigureAwait(false))
            {
                if (row.TryGetValue(column, out var name) && name is string text)
                {
                    names.Add(text);
                }
            }
        }
        catch (Exception error) when (error is not OperationCanceledException)
        {
            // Some statements, such as SHOW, cannot be described. Their result stays empty without names.
            return [];
        }

        return [.. names];
    }
}
