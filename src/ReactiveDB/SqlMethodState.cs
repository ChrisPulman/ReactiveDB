// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.Immutable;
using Records = System.Collections.Immutable.ImmutableDictionary<object, ReactiveDB.SqlRecord>;

namespace ReactiveDB;

/// <summary>Keeps a structure built for an earlier version together with the rows changed since then.</summary>
/// <typeparam name="T">Built structure.</typeparam>
/// <param name="built">Structure shared with an earlier version, or null.</param>
/// <param name="changed">Row keys changed after the structure was built.</param>
internal sealed class SqlMethodState<T>(T? built, ImmutableHashSet<object> changed)
    where T : class, ISqlMethodStructure
{
    /// <summary>Changed rows that never cause a rebuild.</summary>
    private const int MinimumChanges = 256;

    /// <summary>Share of the entries that can change before a rebuild.</summary>
    private const int ChangeDivisor = 8;

    /// <summary>Serializes the first build of this version.</summary>
    private readonly Lock _gate = new();

    /// <summary>The built structure, or null.</summary>
    private T? _built = built;

    /// <summary>Gets the structure, or null before the first use.</summary>
    internal T? Built => Volatile.Read(ref _built);

    /// <summary>Gets the rows that the structure does not describe.</summary>
    internal ImmutableHashSet<object> Changed => changed;

    /// <summary>Records changed rows and drops the structure when too many changed.</summary>
    /// <param name="keys">Changed row keys.</param>
    /// <returns>State of the next version.</returns>
    internal SqlMethodState<T> Change(ICollection<object> keys) =>
        Built is { } current && changed.Count + (long)keys.Count <= Math.Max(MinimumChanges, current.Count / ChangeDivisor)
            ? new(current, changed.Union(keys))
            : new(null, []);

    /// <summary>Gets the structure and builds it once for this version.</summary>
    /// <param name="rows">Rows of this version.</param>
    /// <param name="build">Builds a structure over all rows.</param>
    /// <param name="token">Cancellation token.</param>
    /// <returns>The structure.</returns>
    internal T Get(Records rows, Func<Records, CancellationToken, T> build, CancellationToken token)
    {
        lock (_gate)
        {
            return _built ??= build(rows, token);
        }
    }
}
