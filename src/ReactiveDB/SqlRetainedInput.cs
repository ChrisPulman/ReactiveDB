// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Charges retained values and collection capacity against the current query.</summary>
internal static class SqlRetainedInput
{
    /// <summary>Allowance for the slot, box, hash bucket and spare capacity.</summary>
    private const long Slot = 96;

    /// <summary>Reserves storage before retaining a new value.</summary>
    /// <param name="value">Retained SQL payload.</param>
    /// <returns>Bytes to return when the operator releases its state.</returns>
    /// <exception cref="InvalidOperationException">The query has insufficient memory.</exception>
    internal static long Charge(object? value)
    {
        if (SqlStatementLimits.Resources is not { } account)
        {
            return 0;
        }

        var payload = value is SqlReductionPair pair
            ? SqlRecursiveSize.MeasureValue(pair.First) + SqlRecursiveSize.MeasureValue(pair.Second)
            : SqlRecursiveSize.MeasureValue(value);
        var bytes = Slot + payload;
        return account.TryReserve(bytes) ? bytes : throw new InvalidOperationException("Retained SQL input exceeds query_memory_bytes.");
    }
}
