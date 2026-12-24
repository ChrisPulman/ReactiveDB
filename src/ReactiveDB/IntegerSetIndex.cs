// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace ReactiveDB;

/// <summary>Indexes whole logical rows without retaining borrowed column buffers.</summary>
/// <param name="operation">Set operation for this enumeration.</param>
internal sealed class IntegerSetIndex(IntegerSetOperation operation)
{
    /// <summary>Statement budget for complete logical rows.</summary>
    private readonly SqlStatementLimits _limits = SqlStatementLimits.Active;

    /// <summary>Gets retained keys for promotion to SQL row comparison.</summary>
    internal Dictionary<long[], long> Counts { get; } =
#if NET11_0_OR_GREATER
        [with(IntegerSetComparer.Instance)];
#else
        new(IntegerSetComparer.Instance);
#endif

    /// <summary>Records a row from the right operand.</summary>
    /// <param name="key">Reusable key scratch space.</param>
    /// <exception cref="OverflowException">A multiplicity exceeds the supported range.</exception>
    internal void AddRight(ReadOnlySpan<long> key)
    {
        var lookup = Counts.GetAlternateLookup<ReadOnlySpan<long>>();
        CheckCapacity(key);
        ref var count = ref CollectionsMarshal.GetValueRefOrAddDefault(lookup, key, out _);
        count = operation is IntegerSetOperation.IntersectAll or IntegerSetOperation.ExceptAll ? checked(count + 1) : 1;
    }

    /// <summary>Tests a row and consumes its match or records its first appearance.</summary>
    /// <param name="key">Borrowed logical row.</param>
    /// <returns>Whether this occurrence should be emitted.</returns>
    internal bool Accept(ReadOnlySpan<long> key)
    {
        var lookup = Counts.GetAlternateLookup<ReadOnlySpan<long>>();
        if (operation is IntegerSetOperation.Union or IntegerSetOperation.Except)
        {
            CheckCapacity(key);
            return lookup.TryAdd(key, 1);
        }

        if (operation == IntegerSetOperation.Intersect)
        {
            return lookup.Remove(key);
        }

        ref var count = ref CollectionsMarshal.GetValueRefOrNullRef(lookup, key);
        var matched = !System.Runtime.CompilerServices.Unsafe.IsNullRef(ref count) && count > 0;
        if (matched)
        {
            count--;
        }

        return matched == (operation == IntegerSetOperation.IntersectAll);
    }

    /// <summary>Probes a full index without allocating a copy of the candidate.</summary>
    /// <param name="key">Borrowed key.</param>
    private void CheckCapacity(ReadOnlySpan<long> key)
    {
        if (Counts.Count >= _limits.BufferRows && !Counts.GetAlternateLookup<ReadOnlySpan<long>>().ContainsKey(key))
        {
            _limits.CheckBuffer(Counts.Count + 1L);
        }
    }
}
