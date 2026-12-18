// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;

namespace ReactiveDB;

/// <summary>An immutable, explicitly refreshed catalog of snapshot full-text payloads.</summary>
/// <typeparam name="TPayload">Immutable index payload supplied by the caller.</typeparam>
[System.Diagnostics.DebuggerDisplay("Count = {Count}")]
internal sealed class FullTextIndexCatalog<TPayload>
    where TPayload : class
{
    /// <summary>Immutable scoped entries.</summary>
    private readonly ImmutableDictionary<string, FullTextIndexSnapshot<TPayload>> _indexes;

    /// <summary>Initializes a new instance of the <see cref="FullTextIndexCatalog{TPayload}"/> class.</summary>
    internal FullTextIndexCatalog()
        : this(ImmutableDictionary.Create<string, FullTextIndexSnapshot<TPayload>>(StringComparer.Ordinal))
    {
    }

    /// <summary>Initializes a new instance of the <see cref="FullTextIndexCatalog{TPayload}"/> class.</summary>
    /// <param name="indexes">Entries.</param>
    private FullTextIndexCatalog(ImmutableDictionary<string, FullTextIndexSnapshot<TPayload>> indexes) => _indexes = indexes;

    /// <summary>Gets the number of scoped indexes.</summary>
    internal int Count => _indexes.Count;

    /// <summary>Finds a scoped index. Previously returned entries survive rebuild and drop.</summary>
    /// <param name="scope">Exact, ordinal scope identifier.</param>
    /// <returns>The immutable index entry.</returns>
    internal FullTextIndexSnapshot<TPayload> Get(string scope)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(scope);
        return _indexes[scope];
    }

    /// <summary>Creates a scoped index, publishing only after the factory succeeds.</summary>
    /// <param name="scope">Exact scope identifier.</param>
    /// <param name="snapshot">Retained immutable source.</param>
    /// <param name="analyzerIdentity">Versioned analyzer identity, including its configuration.</param>
    /// <param name="factory">Factory which must return an immutable payload.</param>
    /// <returns>A new catalog.</returns>
    /// <exception cref="InvalidOperationException">Duplicate scope or null payload.</exception>
    internal FullTextIndexCatalog<TPayload> Create(string scope, DatabaseSnapshot snapshot, string analyzerIdentity, Func<DatabaseSnapshot, TPayload> factory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(scope);
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentException.ThrowIfNullOrWhiteSpace(analyzerIdentity);
        ArgumentNullException.ThrowIfNull(factory);
        if (_indexes.ContainsKey(scope))
        {
            throw new InvalidOperationException("The scoped index already exists.");
        }

        var payload = factory(snapshot) ?? throw new InvalidOperationException("The index factory returned null.");
        return new(_indexes.Add(scope, new(snapshot, analyzerIdentity, payload)));
    }

    /// <summary>Replaces an existing scoped index atomically in a new catalog.</summary>
    /// <param name="scope">Existing scope.</param>
    /// <param name="snapshot">New retained source.</param>
    /// <param name="analyzerIdentity">New versioned analyzer identity.</param>
    /// <param name="factory">Immutable payload factory.</param>
    /// <returns>A new catalog. Failure leaves this catalog unchanged.</returns>
    internal FullTextIndexCatalog<TPayload> Rebuild(string scope, DatabaseSnapshot snapshot, string analyzerIdentity, Func<DatabaseSnapshot, TPayload> factory)
    {
        _ = Get(scope);
        return Drop(scope).Create(scope, snapshot, analyzerIdentity, factory);
    }

    /// <summary>Drops an existing scope from a new catalog.</summary>
    /// <param name="scope">Existing scope.</param>
    /// <returns>A new catalog.</returns>
    internal FullTextIndexCatalog<TPayload> Drop(string scope)
    {
        _ = Get(scope);
        return new(_indexes.Remove(scope));
    }
}
