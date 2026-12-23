// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace ReactiveDB;

/// <summary>Tracks membership and remaining multiplicities for one enumeration.</summary>
/// <typeparam name="T">Physical key representation.</typeparam>
/// <param name="operation">Set semantics.</param>
/// <param name="comparer">Optional equality policy.</param>
internal sealed class SetKeyState<T>(IntegerSetOperation operation, IEqualityComparer<T>? comparer)
    where T : notnull
{
    /// <summary>Gets the keys retained for comparison or promotion.</summary>
    internal Dictionary<T, long> Counts { get; } =
#if NET11_0_OR_GREATER
        [with(comparer)];
#else
        new(comparer);
#endif

    /// <summary>Indexes a key from the right input of an intersection or difference.</summary>
    /// <param name="key">Physical key.</param>
    internal void AddRight(T key)
    {
        ref var count = ref CollectionsMarshal.GetValueRefOrAddDefault(Counts, key, out _);
        count = operation is IntegerSetOperation.IntersectAll or IntegerSetOperation.ExceptAll ? checked(count + 1) : 1;
    }

    /// <summary>Consumes one input occurrence.</summary>
    /// <param name="key">Physical key.</param>
    /// <returns>Whether this occurrence should be emitted.</returns>
    internal bool Accept(T key) => operation switch
    {
        IntegerSetOperation.UnionAll => true,
        IntegerSetOperation.Union or IntegerSetOperation.Except => Counts.TryAdd(key, 1),
        IntegerSetOperation.Intersect => Counts.Remove(key),
        _ => Consume(key) == (operation == IntegerSetOperation.IntersectAll),
    };

    /// <summary>Consumes at most one outstanding match.</summary>
    /// <param name="key">Probe key.</param>
    /// <returns>Whether the right input had a remaining match.</returns>
    private bool Consume(T key)
    {
        ref var count = ref CollectionsMarshal.GetValueRefOrNullRef(Counts, key);
        if (System.Runtime.CompilerServices.Unsafe.IsNullRef(ref count) || count == 0)
        {
            return false;
        }

        count--;
        return true;
    }
}
