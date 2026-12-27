// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.CompilerServices;

namespace ReactiveDB;

/// <summary>Bounds materialized containers independently of their wire counts.</summary>
public static partial class AvroFile
{
    /// <summary>Conservative record and dictionary entry overhead in bytes.</summary>
    private const int RecordAllocationBytes = 128;

    /// <summary>Array builder and final array storage per entry.</summary>
    private const int ArrayAllocationBytes = 24;

    /// <summary>Maximum materialization amplification relative to decoded bytes.</summary>
    private const int AllocationExpansion = 1024;

    /// <summary>Budgets follow private streams without retaining disposed blocks.</summary>
    private static readonly ConditionalWeakTable<Stream, AllocationBudget> AllocationBudgets = new();

    /// <summary>Charges container storage before allocating or iterating declared entries.</summary>
    /// <param name="source">Private decoded block.</param>
    /// <param name="bytes">Conservative storage estimate.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void ChargeAllocation(Stream source, long bytes) =>
        GetAllocationBudget(source).Charge(bytes);

    /// <summary>Gets the shared allowance for a private decoded block.</summary>
    /// <param name="source">Private decoded block.</param>
    /// <returns>The block's materialization allowance.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static AllocationBudget GetAllocationBudget(Stream source) =>
        AllocationBudgets.GetValue(source, static input => new(input.Length));

    /// <summary>Shares the enclosing budget with a byte-delimited collection.</summary>
    /// <param name="source">Enclosing block.</param>
    /// <param name="token">Read cancellation.</param>
    /// <returns>The collection block.</returns>
    private static MemoryStream ReadCollectionBlock(Stream source, CancellationToken token)
    {
        var block = ReadBlock(Bytes(source, token));
        AllocationBudgets.Add(block, GetAllocationBudget(source));
        return block;
    }

    /// <summary>One cumulative allowance shared by all containers in a decoded block.</summary>
    /// <param name="length">Actual decoded byte count.</param>
    private sealed class AllocationBudget(long length)
    {
        /// <summary>Remaining estimated container storage.</summary>
        private long _remaining = Math.Min(MaximumBytes, Math.Max(DecodeBufferBytes, length * AllocationExpansion));

        /// <summary>Reserves storage before constructing attacker-controlled containers.</summary>
        /// <param name="bytes">Requested estimated storage.</param>
        /// <exception cref="InvalidDataException">Materialization exceeds the block allowance.</exception>
        internal void Charge(long bytes)
        {
            if (bytes > _remaining)
            {
                _remaining = 0;
                throw new InvalidDataException("Avro materialization exceeds the block allocation limit.");
            }

            _remaining -= bytes;
        }
    }
}
