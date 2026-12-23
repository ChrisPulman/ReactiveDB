// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace ReactiveDB;

/// <summary>One document's token count and owned positional postings.</summary>
internal sealed class Bm25Document
{
    /// <summary>Initializes a new instance of the <see cref="Bm25Document"/> class.</summary>
    /// <param name="key">Document key.</param>
    /// <param name="tokens">Normalized tokens and their original positions.</param>
    /// <param name="token">Cancellation signal.</param>
    /// <exception cref="ArgumentNullException">The key or token list is null.</exception>
    /// <exception cref="ArgumentException">A token has null or empty text.</exception>
    internal Bm25Document(object key, IReadOnlyList<(string Text, int Position)> tokens, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(tokens);
        token.ThrowIfCancellationRequested();
        Key = key;
        Length = tokens.Count;
        Terms = [];
        for (var index = 0; index < Length; index++)
        {
            token.ThrowIfCancellationRequested();
            var (text, position) = tokens[index];
            ArgumentException.ThrowIfNullOrEmpty(text);

            ref var positions = ref CollectionsMarshal.GetValueRefOrAddDefault(Terms, text, out _);
            positions ??= [];
            _ = positions.Add(position);
        }
    }

    /// <summary>Gets the document's key.</summary>
    internal object Key { get; }

    /// <summary>Gets the number of tokens, including repeated terms.</summary>
    internal int Length { get; }

    /// <summary>Gets the owned term positions, treated as immutable after publication.</summary>
    internal Dictionary<string, HashSet<int>> Terms { get; }
}
