// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Streams equality join pairs from a compact build-side index.</summary>
internal static class SqlIndexedJoin
{
    /// <summary>Executes inner and outer equality joins without reading ahead on the probe stream.</summary>
    /// <param name="left">Probe rows.</param>
    /// <param name="right">Build rows.</param>
    /// <param name="leftKey">Bound left key selector.</param>
    /// <param name="rightKey">Bound right key selector.</param>
    /// <param name="kind">Normalized SQL join kind.</param>
    /// <param name="comparer">Bound SQL comparison policies.</param>
    /// <param name="token">Enumeration cancellation.</param>
    /// <returns>Matching and preserved rows.</returns>
    internal static async IAsyncEnumerable<SqlJoinPair> Execute(
        IAsyncEnumerable<object> left,
        IAsyncEnumerable<Row> right,
        Func<object, object> leftKey,
        Func<Row, object> rightKey,
        string kind,
        IEqualityComparer<object> comparer,
        [EnumeratorCancellation] CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var preserve = kind is "RIGHT" or "FULL";
        var buffer = new SqlJoinBuffer(comparer, preserve);
        await buffer.BuildAsync(right, rightKey, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        await foreach (var row in left.WithCancellation(token).ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            var head = buffer.Find(leftKey(row), token);
            if (head < 0 && kind is "LEFT" or "FULL")
            {
                yield return new(row, null);
            }

            for (var match = head; match >= 0; match = buffer.Index.Next(match))
            {
                token.ThrowIfCancellationRequested();
                yield return new(row, buffer.Rows[match]);
            }
        }

        token.ThrowIfCancellationRequested();
        if (preserve)
        {
            foreach (var row in buffer.Unmatched(token))
            {
                yield return new(null, row);
            }
        }
    }
}
