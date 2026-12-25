// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Files;

/// <summary>Queries one Parquet file through its row group index, which reads only the needed columns and groups.</summary>
internal static class ParquetQuery
{
    /// <summary>Starts a query when the direct reader supports it.</summary>
    /// <param name="sql">One query with a single file function.</param>
    /// <param name="call">The file function.</param>
    /// <param name="folder">Directory that holds the file.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>Whether it runs, and its rows positioned on the first one, or null when there are none.</returns>
    internal static async ValueTask<(bool IsRunning, IAsyncEnumerator<IReadOnlyDictionary<string, object?>>? Rows)> TryStartAsync(
        string sql,
        FileCall call,
        string folder,
        CancellationToken cancellationToken)
    {
        var isParquet = call.Function.Equals("read_parquet", StringComparison.OrdinalIgnoreCase) || call.Function.Equals("parquet_scan", StringComparison.OrdinalIgnoreCase);
        if (!isParquet || !IsAlone(sql))
        {
            return default;
        }

        var bound = $"{sql.AsSpan(0, call.Start)}'input'{sql.AsSpan(call.End)}";
        IAsyncEnumerator<IReadOnlyDictionary<string, object?>>? rows = null;
        var isRunning = false;
        try
        {
            var path = new TableFiles(folder, string.Empty).Resolve(call.Path!);
            rows = FileLimits.GuardAsync(ReadAsync(path, bound, cancellationToken), path, cancellationToken).GetAsyncEnumerator(cancellationToken);
            if (await rows.MoveNextAsync().ConfigureAwait(false))
            {
                return (true, rows);
            }

            isRunning = true;
        }
        catch (Exception error) when (error is not (OperationCanceledException or FileLimitException))
        {
            // The ordinary reader supports more, and reports the actual problem otherwise.
        }

        if (rows is not null)
        {
            await rows.DisposeAsync().ConfigureAwait(false);
        }

        return (isRunning, null);
    }

    /// <summary>Reads rows while the file is open.</summary>
    /// <param name="path">Full path.</param>
    /// <param name="sql">Query over the input.</param>
    /// <param name="cancellationToken">Stops the query.</param>
    /// <returns>Rows.</returns>
    private static async IAsyncEnumerable<IReadOnlyDictionary<string, object?>> ReadAsync(
        string path,
        string sql,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await using var stream = TableFiles.OpenShared(path);
        await foreach (var row in Parquet.QueryParquetAsync(stream, sql, FileLimits.Parquet(path), cancellationToken).ConfigureAwait(false))
        {
            yield return row;
        }
    }

    /// <summary>Reports whether a statement is a SELECT with a single source.</summary>
    /// <param name="sql">One query.</param>
    /// <returns>Whether no other table is named.</returns>
    private static bool IsAlone(string sql)
    {
        var words = new SqlWords(sql);
        if (!words.MoveNext() || !Is(words.Current, "SELECT"))
        {
            return false;
        }

        var sources = 0;
        while (words.MoveNext())
        {
            if (Is(words.Current, "JOIN"))
            {
                return false;
            }

            sources += Is(words.Current, "FROM") ? 1 : 0;
        }

        return sources == 1;
    }

    /// <summary>Compares a keyword without regard to case.</summary>
    /// <param name="word">Input word.</param>
    /// <param name="keyword">Expected keyword.</param>
    /// <returns>Whether they match.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private static bool Is(ReadOnlySpan<char> word, string keyword) => word.Equals(keyword, StringComparison.OrdinalIgnoreCase);
}
