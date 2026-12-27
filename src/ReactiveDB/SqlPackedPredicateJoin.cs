// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Runtime.CompilerServices;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Evaluates an arbitrary join condition by replaying the build input from packed storage.</summary>
/// <param name="resources">Statement resource account.</param>
/// <param name="left">Probe rows.</param>
/// <param name="names">Build columns.</param>
/// <param name="condition">Three-valued match condition.</param>
/// <param name="kind">Normalized join kind.</param>
internal sealed class SqlPackedPredicateJoin(
    SqlQueryResources resources,
    IAsyncEnumerable<object> left,
    string[] names,
    SqlJoinTest condition,
    string kind) : ISqlJoinStore
{
    /// <summary>Bits in one byte of the match map.</summary>
    private const int ByteBits = 8;

    /// <summary>Replayable build rows.</summary>
    private readonly SqlRecursiveSpillBuffer _rows = new(resources, names);

    /// <summary>Matched build rows, when unmatched rows are returned.</summary>
    private BitArray? _matched;

    /// <summary>Reservation of the match map.</summary>
    private long _reserved;

    /// <inheritdoc/>
    public void Dispose()
    {
        _rows.Dispose();
        resources.Release(_reserved);
        _reserved = 0;
    }

    /// <inheritdoc/>
    public async ValueTask BuildAsync(IAsyncEnumerable<Row> rows, CancellationToken token)
    {
        var limits = SqlStatementLimits.Active;
        var reader = rows.GetAsyncEnumerator(token);
        try
        {
            while (await reader.MoveNextAsync().ConfigureAwait(false))
            {
                limits.CheckBuffer(_rows.Count + 1L);
                _rows.Add(reader.Current, token);
            }
        }
        finally
        {
            await reader.DisposeAsync().ConfigureAwait(false);
        }

        if (kind is not ("RIGHT" or "FULL"))
        {
            return;
        }

        var bytes = (_rows.Count / ByteBits) + 1;
        if (!resources.TryReserve(bytes))
        {
            throw new InvalidOperationException("Join match map exceeded query_memory_bytes.");
        }

        _reserved = bytes;
        _matched = new(_rows.Count);
    }

    /// <inheritdoc/>
    public async IAsyncEnumerable<SqlJoinPair> ProbeAsync([EnumeratorCancellation] CancellationToken token)
    {
        await foreach (var row in left.WithCancellation(token).ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            var found = false;
            await using var matches = MatchesAsync(row, token);
            while (await matches.MoveNextAsync().ConfigureAwait(false))
            {
                found = true;
                if (kind is "SEMI" or "ANTI")
                {
                    break;
                }

                yield return matches.Current;
            }

            if (found ? kind == "SEMI" : kind is "LEFT" or "FULL" or "ANTI")
            {
                yield return new(row, null);
            }
        }

        foreach (var row in Unmatched(token))
        {
            yield return new(null, row);
        }
    }

    /// <summary>Returns the build rows that no probe matched.</summary>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Unmatched rows in encounter order.</returns>
    private IEnumerable<Row> Unmatched(CancellationToken token)
    {
        if (_matched is not { } matched)
        {
            yield break;
        }

        var index = 0;
        foreach (var row in _rows.Read(token))
        {
            if (!matched[index])
            {
                yield return row;
            }

            index++;
        }
    }

    /// <summary>Evaluates the condition against every build row in encounter order.</summary>
    /// <param name="row">Probe row.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Qualifying pairs.</returns>
    private async IAsyncEnumerator<SqlJoinPair> MatchesAsync(object row, CancellationToken token)
    {
        if (condition.Left is { } prepare)
        {
            await prepare(new(row, null), token).ConfigureAwait(false);
        }

        var index = 0;
        foreach (var candidate in _rows.Read(token))
        {
            token.ThrowIfCancellationRequested();
            var pair = new SqlJoinPair(row, candidate);
            if (condition.Prepare is { } operands)
            {
                await operands(pair, token).ConfigureAwait(false);
            }

            if (condition.Test(pair) == true)
            {
                _matched?.Set(index, true);
                yield return pair;
            }

            index++;
        }
    }
}
