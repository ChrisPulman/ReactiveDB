// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Pages sorted batches and retains SQL boundary peers.</summary>
internal sealed partial class SqlVectorizedPlan
{
    /// <summary>Sorts all retained rows and extracts the requested stable page.</summary>
    /// <param name="entries">Rows and their ordering keys.</param>
    /// <param name="limit">Maximum row count.</param>
    /// <param name="offset">Number of ordered rows to skip.</param>
    /// <param name="keys">Execution-local calculated secondary values.</param>
    /// <param name="token">Cancellation.</param>
    /// <returns>The requested page, including boundary peers when requested.</returns>
    private async ValueTask<SqlRecord[]> SortPageAsync(List<OrderedEntry> entries, int limit, int offset, SqlRetainedKeys? keys, CancellationToken token)
    {
        await AsyncWork.SortAsync(entries, (left, right) => Compare(in left, in right, keys), token).ConfigureAwait(false);
        var start = Math.Min(offset, entries.Count);
        var count = Math.Min(limit, entries.Count - start);
        var end = start + count;
        if (_withTies && count > 0 && end < entries.Count)
        {
            var boundary = entries[end - 1];
            while (end < entries.Count)
            {
                token.ThrowIfCancellationRequested();
                var next = entries[end];
                if (CompareKeys(in boundary, in next, keys) != 0)
                {
                    break;
                }

                end++;
            }
        }

        var result = new SqlRecord[end - start];
        for (var index = 0; index < result.Length; index++)
        {
            token.ThrowIfCancellationRequested();
            result[index] = entries[start + index].Row;
        }

        token.ThrowIfCancellationRequested();
        return result;
    }
}
