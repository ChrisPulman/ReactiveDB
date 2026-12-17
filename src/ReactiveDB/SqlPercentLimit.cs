// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Applies percentage pagination to completed query results.</summary>
internal static class SqlPercentLimit
{
    /// <summary>Percentage representing the entire result.</summary>
    internal const int Whole = 100;

    /// <summary>Buffers the complete result before calculating the percentage count.</summary>
    /// <param name="source">Ordered projected results.</param>
    /// <param name="percent">Percentage between zero and 100.</param>
    /// <param name="offset">Number of rows to skip.</param>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>The requested result page.</returns>
    internal static async IAsyncEnumerable<Row> Read(IAsyncEnumerable<Row> source, decimal percent, int offset, [EnumeratorCancellation] CancellationToken token)
    {
        var rows = new List<Row>();
        await foreach (var row in source.WithCancellation(token).ConfigureAwait(false))
        {
            rows.Add(row);
        }

        var count = (int)(rows.Count * percent / Whole);
        for (var index = offset; index < rows.Count && index - offset < count; index++)
        {
            token.ThrowIfCancellationRequested();
            yield return rows[index];
        }
    }
}
