// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections;
using System.Runtime.CompilerServices;
using Row = System.Collections.Generic.IReadOnlyDictionary<string, object?>;

namespace ReactiveDB;

/// <summary>Joins on one or more equality keys from a file clustered by key hash.</summary>
/// <param name="resources">Statement resource account.</param>
/// <param name="left">Probe rows.</param>
/// <param name="names">Build columns.</param>
/// <param name="keys">Key columns and their comparison.</param>
/// <param name="kind">Normalized join kind.</param>
internal sealed class SqlPackedKeyJoin(
    SqlQueryResources resources,
    IAsyncEnumerable<object> left,
    string[] names,
    (string Left, string Right, string[] Shared, SqlJoinKeys Comparer) keys,
    string kind) : ISqlJoinStore
{
    /// <summary>Bits in one byte of the match map.</summary>
    private const int ByteBits = 8;

    /// <summary>Whether only the presence of a match is needed.</summary>
    private readonly bool _existence = kind is "SEMI" or "ANTI";

    /// <summary>Whether unmatched build rows are returned.</summary>
    private readonly bool _preserve = kind is "RIGHT" or "FULL";

    /// <summary>Statement row limit, captured with the resource account.</summary>
    private readonly SqlStatementLimits _limits = SqlStatementLimits.Active;

    /// <summary>Hash and equality of the bound keys.</summary>
    private readonly IEqualityComparer<object> _comparer = keys.Comparer;

    /// <summary>Clustered rows.</summary>
    private readonly SqlPackedJoinIndex _index = new(resources);

    /// <summary>Distinct keys of the hash being written, with the position of their first row.</summary>
    private readonly List<(object Key, long Head)> _run = [];

    /// <summary>Stored columns, limited to the keys when no build row is returned.</summary>
    private readonly string[] _columns = Stored(names, keys.Right, keys.Shared, kind);

    /// <summary>Positions of the stored columns.</summary>
    private readonly Dictionary<string, int> _ordinals =
#if NET11_0_OR_GREATER
        [with(StringComparer.OrdinalIgnoreCase)];
#else
        new(StringComparer.OrdinalIgnoreCase);
#endif

    /// <summary>Build rows without a comparable key.</summary>
    private SqlRecursiveSpillBuffer? _nulls;

    /// <summary>First rows of the matched keys.</summary>
    private BitArray? _matched;

    /// <summary>Hash of the current run.</summary>
    private long _hash;

    /// <summary>Number of rows with a key.</summary>
    private int _count;

    /// <summary>Number of rows or keys counted against the statement limit.</summary>
    private long _retained;

    /// <summary>Reservation of the match map.</summary>
    private long _reserved;

    /// <inheritdoc/>
    public void Dispose()
    {
        _index.Dispose();
        _nulls?.Dispose();
        resources.Release(_reserved);
        _reserved = 0;
    }

    /// <inheritdoc/>
    public async ValueTask BuildAsync(IAsyncEnumerable<Row> rows, CancellationToken token)
    {
        for (var index = 0; index < _columns.Length; index++)
        {
            _ordinals[_columns[index]] = index;
        }

        var reader = SortAsync(ReadKeysAsync(), token).GetAsyncEnumerator(token);
        try
        {
            while (await reader.MoveNextAsync().ConfigureAwait(false))
            {
                Store(reader.Current, token);
            }
        }
        finally
        {
            await reader.DisposeAsync().ConfigureAwait(false);
        }

        _index.Seal(token);
        if (!_preserve)
        {
            return;
        }

        var bytes = (_count / ByteBits) + 1;
        if (!resources.TryReserve(bytes))
        {
            throw new InvalidOperationException("Join match map exceeded query_memory_bytes.");
        }

        _reserved = bytes;
        _matched = new(_count);

        // The sort consumes this sequence with the build's cancellation token.
        async IAsyncEnumerable<SqlSortEntry> ReadKeysAsync()
        {
            await foreach (var row in rows.WithCancellation(token).ConfigureAwait(false))
            {
                token.ThrowIfCancellationRequested();
                if (keys.Comparer.Read(row, keys.Right) is { } key)
                {
                    if (!_existence)
                    {
                        Retain();
                    }

                    yield return new(_count, [(long)_comparer.GetHashCode(key)], Array.ConvertAll(_columns, name => row[name]));
                    _count++;
                }
                else if (_preserve)
                {
                    Retain();
                    (_nulls ??= new(resources, _columns)).Add(row, token);
                }
            }
        }
    }

    /// <inheritdoc/>
    public async IAsyncEnumerable<SqlJoinPair> ProbeAsync([EnumeratorCancellation] CancellationToken token)
    {
        await foreach (var row in left.WithCancellation(token).ConfigureAwait(false))
        {
            token.ThrowIfCancellationRequested();
            var found = false;
            foreach (var match in Matches(row, token))
            {
                found = true;
                if (_existence)
                {
                    break;
                }

                yield return new(row, match);
            }

            if (found ? kind == "SEMI" : kind is "LEFT" or "FULL" or "ANTI")
            {
                yield return new(row, null);
            }
        }

        if (_matched is not { } matched)
        {
            yield break;
        }

        await using var unmatched = UnmatchedAsync(matched, token);
        while (await unmatched.MoveNextAsync().ConfigureAwait(false))
        {
            yield return new(null, unmatched.Current);
        }
    }

    /// <summary>Selects the build columns that the join needs.</summary>
    /// <param name="names">All build columns.</param>
    /// <param name="key">Scalar key column.</param>
    /// <param name="shared">Coalesced key columns.</param>
    /// <param name="kind">Join kind.</param>
    /// <returns>Stored columns.</returns>
    private static string[] Stored(string[] names, string key, string[] shared, string kind)
    {
        if (kind is not ("SEMI" or "ANTI"))
        {
            return names;
        }

        return shared.Length > 1 ? shared : [key];
    }

    /// <summary>Preserves SQL ordering of null keys followed by unmatched keys in discovery order.</summary>
    /// <param name="matched">First rows of the matched keys.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Unmatched build rows.</returns>
    private async IAsyncEnumerator<Row> UnmatchedAsync(BitArray matched, CancellationToken token)
    {
        if (_nulls is { } nulls)
        {
            await foreach (var row in nulls.WithCancellation(token).ConfigureAwait(false))
            {
                yield return row;
            }
        }

        await foreach (var entry in SortAsync(ReadUnmatched(matched, token).ToAsyncEnumerable(), token).ConfigureAwait(false))
        {
            yield return Restore(entry);
        }
    }

    /// <summary>Selects the rows of unmatched keys.</summary>
    /// <param name="matched">First rows of the matched keys.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Rows keyed by the first position of their key.</returns>
    private IEnumerable<SqlSortEntry> ReadUnmatched(BitArray matched, CancellationToken token)
    {
        foreach (var entry in _index.Read(token))
        {
            if (!matched[(int)(long)entry.Keys[0]!])
            {
                yield return entry;
            }
        }
    }

    /// <summary>Orders entries by their single integer key and then by position.</summary>
    /// <param name="entries">Unordered entries.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Ordered entries.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private IAsyncEnumerable<SqlSortEntry> SortAsync(IAsyncEnumerable<SqlSortEntry> entries, CancellationToken token) =>
        new SqlExternalSort(resources, [new("key", false, false)], int.MaxValue, packed: true).PageAsync(entries, 0, int.MaxValue, false, token);

    /// <summary>Counts a retained row or key against the statement limit.</summary>
    private void Retain()
    {
        _retained++;
        _limits.CheckBuffer(_retained);
    }

    /// <summary>Links a row to the first row of its key and writes it.</summary>
    /// <param name="entry">Row in hash order.</param>
    /// <param name="token">Statement cancellation.</param>
    private void Store(SqlSortEntry entry, CancellationToken token)
    {
        var hash = (long)entry.Keys[0]!;
        if (hash != _hash)
        {
            _run.Clear();
            _hash = hash;
        }

        var key = keys.Comparer.Read(Restore(entry), keys.Right);
        var index = _run.FindIndex(item => _comparer.Equals(item.Key, key));
        if (index < 0)
        {
            index = _run.Count;
            _run.Add((key, entry.Position));
            if (_existence)
            {
                Retain();
            }
        }
        else if (_existence)
        {
            return;
        }

        _index.Append(hash, new(entry.Position, [_run[index].Head], entry.Payload), token);
    }

    /// <summary>Finds the build rows of one probe and records the match.</summary>
    /// <param name="row">Probe row.</param>
    /// <param name="token">Statement cancellation.</param>
    /// <returns>Matching build rows in encounter order.</returns>
    private IEnumerable<Row> Matches(object row, CancellationToken token)
    {
        if (keys.Comparer.Read(row, keys.Left) is not { } key)
        {
            yield break;
        }

        foreach (var entry in _index.Find(_comparer.GetHashCode(key), token))
        {
            var match = Restore(entry);
            if (!_comparer.Equals(key, keys.Comparer.Read(match, keys.Right)))
            {
                continue;
            }

            _matched?.Set((int)(long)entry.Keys[0]!, true);
            yield return match;
        }
    }

    /// <summary>Rebuilds a stored row.</summary>
    /// <param name="entry">Stored cells.</param>
    /// <returns>Build row.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private SqlOutputRow Restore(SqlSortEntry entry) => new(_ordinals, (object?[])entry.Payload!);
}
