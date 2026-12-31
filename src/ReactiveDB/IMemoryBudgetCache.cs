// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>A page cache that shares a <see cref="MemoryBudget"/>. The budget calls it without holding a lock, except for the byte count.</summary>
internal interface IMemoryBudgetCache
{
    /// <summary>Gets the bytes of the cached pages without taking a lock.</summary>
    long ResidentBytes { get; }

    /// <summary>Evicts pages and returns their bytes to the budget.</summary>
    /// <param name="bytes">Wanted bytes. Zero or less evicts nothing.</param>
    /// <returns>Bytes returned, which are fewer when the cache is empty.</returns>
    long Trim(long bytes);
}
