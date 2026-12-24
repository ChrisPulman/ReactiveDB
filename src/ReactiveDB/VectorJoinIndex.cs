// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace ReactiveDB;

/// <summary>Indexes build rows by join key while preserving their input order.</summary>
/// <typeparam name="TKey">The non-null join key type.</typeparam>
internal sealed class VectorJoinIndex<TKey>
    where TKey : notnull
{
    /// <summary>First and last build row for each non-null key.</summary>
    private readonly Dictionary<TKey, (int Head, int Tail)> _rows;

    /// <summary>Next matching row for every build row, with minus one marking the end.</summary>
    private readonly List<int> _next;

    /// <summary>Initializes a new instance of the <see cref="VectorJoinIndex{TKey}"/> class.</summary>
    internal VectorJoinIndex()
    {
        _rows = [];
        _next = [];
    }

    /// <summary>Initializes a new instance of the <see cref="VectorJoinIndex{TKey}"/> class with existing chains.</summary>
    /// <param name="rows">The indexed chain endpoints.</param>
    /// <param name="next">The shared row links.</param>
    private VectorJoinIndex(Dictionary<TKey, (int Head, int Tail)> rows, List<int> next)
    {
        _rows = rows;
        _next = next;
    }

    /// <summary>Gets the number of build rows, including rows with null keys.</summary>
    internal int Count => _next.Count;

    /// <summary>Gets the indexed chain endpoints in insertion order.</summary>
    internal Dictionary<TKey, (int Head, int Tail)>.ValueCollection Chains => _rows.Values;

    /// <summary>Promotes the indexed keys to objects while sharing the row links.</summary>
    /// <param name="comparer">The comparer for promoted keys.</param>
    /// <param name="token">Request cancellation.</param>
    /// <returns>The promoted index, which takes ownership of the shared row links.</returns>
    internal VectorJoinIndex<object> Promote(IEqualityComparer<object> comparer, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var rows = new Dictionary<object, (int Head, int Tail)>(_rows.Count, comparer);
        foreach (var pair in _rows)
        {
            token.ThrowIfCancellationRequested();
            rows.Add(pair.Key, pair.Value);
        }

        return new(rows, _next);
    }

    /// <summary>Adds the next build row to the chain for its key.</summary>
    /// <param name="key">Non-null join key of the build row.</param>
    internal void Add(TKey key)
    {
        var row = _next.Count;
        _next.Add(-1);
        ref var chain = ref CollectionsMarshal.GetValueRefOrAddDefault(_rows, key, out var exists);
        if (exists)
        {
            _next[chain.Tail] = row;
            chain.Tail = row;
        }
        else
        {
            chain = (row, row);
        }
    }

    /// <summary>Adds a build row with a null key without indexing it for matching.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void AddNull() => _next.Add(-1);

    /// <summary>Finds the first build row for a key.</summary>
    /// <param name="key">Join key to find.</param>
    /// <returns>The first matching row, or minus one when the key is absent.</returns>
    internal int First(TKey key) => _rows.TryGetValue(key, out var chain) ? chain.Head : -1;

    /// <summary>Finds the next build row in a matching key's chain.</summary>
    /// <param name="row">Build row whose successor is requested.</param>
    /// <returns>The next matching row, or minus one at the end of the chain.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal int Next(int row) => _next[row];
}
