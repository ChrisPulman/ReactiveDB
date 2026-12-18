// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Owns the temporal values and identity of one transaction or statement.</summary>
internal sealed class SqlTransactionContext
{
    /// <summary>Process-wide atomic identity allocator.</summary>
    private static ulong _next;

    /// <summary>Gets the UTC transaction start.</summary>
    internal DateTime Started { get; } = TimeProvider.System.GetUtcNow().UtcDateTime;

    /// <summary>Gets the unique unsigned identity, independent of wall time.</summary>
    internal ulong Identity { get; } = Interlocked.Increment(ref _next);
}
