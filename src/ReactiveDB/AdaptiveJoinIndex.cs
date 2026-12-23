// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Indexes join keys using integer storage until a general key is encountered.</summary>
/// <param name="comparer">SQL-compatible comparer used after promotion.</param>
internal sealed class AdaptiveJoinIndex(IEqualityComparer<object> comparer)
{
    /// <summary>Integer index retained until the first general key is encountered.</summary>
    private VectorJoinIndex<long>? _integers = new();

    /// <summary>General index retained after promotion.</summary>
    private VectorJoinIndex<object>? _objects;

    /// <summary>Adds the next build row for a non-null join key.</summary>
    /// <param name="key">Non-null join key of the build row.</param>
    /// <param name="token">Token used to cancel indexing or promotion.</param>
    internal void Add(object key, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (_objects is { } objects)
        {
            objects.Add(key);
        }
        else if (key is long longKey)
        {
            _integers!.Add(longKey);
        }
        else if (key is int intKey)
        {
            _integers!.Add(intKey);
        }
        else
        {
            Promote(token).Add(key);
        }
    }

    /// <summary>Finds the first build row matching a non-null join key.</summary>
    /// <param name="key">Non-null join key to find.</param>
    /// <param name="token">Token used to cancel lookup or promotion.</param>
    /// <returns>The first matching row, or minus one when the key is absent.</returns>
    internal int First(object key, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (_objects is { } objects)
        {
            return objects.First(key);
        }

        if (key is long longKey)
        {
            return _integers!.First(longKey);
        }

        return key is int intKey ? _integers!.First(intKey) : Promote(token).First(key);
    }

    /// <summary>Finds the next build row in a matching key's chain.</summary>
    /// <param name="row">Build row whose successor is requested.</param>
    /// <returns>The next matching row, or minus one at the end of the chain.</returns>
    internal int Next(int row) => _objects is { } objects ? objects.Next(row) : _integers!.Next(row);

    /// <summary>Enumerates key-chain heads in their insertion order.</summary>
    /// <param name="token">Token used to cancel enumeration.</param>
    /// <returns>The first build row for each distinct key.</returns>
    internal IEnumerable<int> Heads(CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (_objects is { } objects)
        {
            foreach (var chain in objects.Chains)
            {
                token.ThrowIfCancellationRequested();
                yield return chain.Head;
            }
        }
        else
        {
            foreach (var chain in _integers!.Chains)
            {
                token.ThrowIfCancellationRequested();
                yield return chain.Head;
            }
        }
    }

    /// <summary>Promotes integer chains while preserving build-row identities.</summary>
    /// <param name="token">Token used to cancel promotion.</param>
    /// <returns>The general index replacing the integer index.</returns>
    private VectorJoinIndex<object> Promote(CancellationToken token)
    {
        var objects = _integers!.Promote(comparer, token);
        _objects = objects;
        _integers = null;
        return objects;
    }
}
