// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace ReactiveDB;

/// <summary>Indexes build rows by integer join key while preserving their input order.</summary>
internal sealed class VectorJoinIndex
{
    /// <summary>First and last build row for each non-null key.</summary>
    private readonly Dictionary<long, (int Head, int Tail)> _rows = [];

    /// <summary>Next matching row for every build row, with minus one marking the end.</summary>
    private readonly List<int> _next = [];

    /// <summary>Gets the number of build rows, including rows with null keys.</summary>
    internal int Count => _next.Count;

    /// <summary>Adds the next build row to the chain for its key.</summary>
    /// <param name="key">Non-null join key of the build row.</param>
    internal void Add(long key)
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
    internal int First(long key) => _rows.TryGetValue(key, out var chain) ? chain.Head : -1;

    /// <summary>Finds the next build row in a matching key's chain.</summary>
    /// <param name="row">Build row whose successor is requested.</param>
    /// <returns>The next matching row, or minus one at the end of the chain.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal int Next(int row) => _next[row];
}
