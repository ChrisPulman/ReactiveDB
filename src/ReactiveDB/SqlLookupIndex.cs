// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Records = System.Collections.Immutable.ImmutableDictionary<object, ReactiveDB.SqlRecord>;

namespace ReactiveDB;

/// <summary>Groups row identities by non-null secondary key.</summary>
/// <param name="Projection">Named columns in index order.</param>
internal sealed record SqlLookupIndex(SqlUniqueIndex Projection)
{
    /// <summary>Gets the immutable groups for a table snapshot.</summary>
    internal ImmutableDictionary<object, ImmutableHashSet<object>> Groups { get; private init; } = ImmutableDictionary<object, ImmutableHashSet<object>>.Empty;

    /// <summary>Updates all non-unique indexes against the same version pair.</summary>
    /// <param name="indexes">Current lookup indexes.</param>
    /// <param name="before">Original rows.</param>
    /// <param name="after">Candidate rows.</param>
    /// <param name="keys">Affected identities.</param>
    /// <param name="token">Build cancellation.</param>
    /// <returns>Updated index set.</returns>
    internal static SqlLookupIndex[] Update(SqlLookupIndex[] indexes, Records before, Records after, ICollection<object> keys, CancellationToken token)
    {
        if (indexes.Length == 0)
        {
            return indexes;
        }

        var result = new SqlLookupIndex[indexes.Length];
        for (var index = 0; index < indexes.Length; index++)
        {
            result[index] = indexes[index].Apply(before, after, keys, token);
        }

        return result;
    }

    /// <summary>Reassigns only affected row identities.</summary>
    /// <param name="before">Prior rows.</param>
    /// <param name="after">Proposed rows.</param>
    /// <param name="keys">Touched identities.</param>
    /// <param name="token">Build cancellation.</param>
    /// <returns>Candidate groups.</returns>
    internal SqlLookupIndex Apply(Records before, Records after, ICollection<object> keys, CancellationToken token)
    {
        var builder = Groups.ToBuilder();
        foreach (var key in keys)
        {
            token.ThrowIfCancellationRequested();
            var old = before.TryGetValue(key, out var previous) ? Projection.Key(previous) : null;
            var next = after.TryGetValue(key, out var proposed) ? Projection.Key(proposed) : null;
            if (Equals(old, next))
            {
                continue;
            }

            if (old is not null)
            {
                Remove(builder, old, key);
            }

            if (next is not null)
            {
                builder[next] = builder.TryGetValue(next, out var group) ? group.Add(key) : ImmutableHashSet.Create(key);
            }
        }

        return this with { Groups = builder.ToImmutable() };
    }

    /// <summary>Removes empty groups after their final row moves.</summary>
    /// <param name="builder">Proposed groups.</param>
    /// <param name="old">Prior group.</param>
    /// <param name="key">Row identity.</param>
    private static void Remove(ImmutableDictionary<object, ImmutableHashSet<object>>.Builder builder, object old, object key)
    {
        var remaining = builder[old].Remove(key);
        if (remaining.IsEmpty)
        {
            _ = builder.Remove(old);
        }
        else
        {
            builder[old] = remaining;
        }
    }
}
