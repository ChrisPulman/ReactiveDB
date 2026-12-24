// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Right rows and compact duplicate links for one SQL equality join.</summary>
/// <param name="comparer">SQL equality for noninteger or mixed keys.</param>
/// <param name="preserve">Whether to emit unmatched build rows.</param>
internal sealed class SqlJoinBuffer(IEqualityComparer<object> comparer, bool preserve)
{
    /// <summary>Rows that cannot participate in equality comparisons.</summary>
    private readonly List<Row>? _nulls = preserve ? [] : null;

    /// <summary>Chain heads that were probed successfully.</summary>
    private System.Collections.BitArray? _matched;

    /// <summary>Gets non-null build rows in encounter order.</summary>
    internal List<Row> Rows { get; } = [];

    /// <summary>Gets the adaptive index over the retained rows.</summary>
    internal AdaptiveJoinIndex Index { get; } = new(comparer);

    /// <summary>Consumes the build stream exactly once.</summary>
    /// <param name="source">Right rows.</param>
    /// <param name="key">Bound key reader.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Build completion.</returns>
    internal async ValueTask BuildAsync(IAsyncEnumerable<Row> source, Func<Row, object> key, CancellationToken token)
    {
        var limits = SqlStatementLimits.Active;
        long retained = 0;
        await using var cursor = source.GetAsyncEnumerator(token);
        while (await cursor.MoveNextAsync().ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            var row = cursor.Current;
            if (key(row) is { } value)
            {
                retained++;
                limits.CheckBuffer(retained);
                Index.Add(value, token);
                Rows.Add(row);
            }
            else if (_nulls is not null)
            {
                retained++;
                limits.CheckBuffer(retained);
                _nulls.Add(row);
            }
        }

        if (_nulls is not null)
        {
            _matched = new(Rows.Count);
        }
    }

    /// <summary>Finds and records the first matching row.</summary>
    /// <param name="key">Probe key.</param>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Chain head or minus one for a miss.</returns>
    internal int Find(object? key, CancellationToken token)
    {
        var head = key is null ? -1 : Index.First(key, token);
        if (head >= 0 && _matched is { } matched)
        {
            matched[head] = true;
        }

        return head;
    }

    /// <summary>Preserves SQL ordering of nulls followed by unmatched key groups.</summary>
    /// <param name="token">Query cancellation.</param>
    /// <returns>Unmatched right rows.</returns>
    internal IEnumerable<Row> Unmatched(CancellationToken token)
    {
        foreach (var row in _nulls!)
        {
            token.ThrowIfCancellationRequested();
            yield return row;
        }

        foreach (var head in Index.Heads(token))
        {
            if (_matched![head])
            {
                continue;
            }

            for (var row = head; row >= 0; row = Index.Next(row))
            {
                token.ThrowIfCancellationRequested();
                yield return Rows[row];
            }
        }
    }
}
