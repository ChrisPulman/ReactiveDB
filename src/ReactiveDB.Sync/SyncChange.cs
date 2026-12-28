// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Globalization;

namespace ReactiveDB.Sync;

/// <summary>An immutable application value change with a stable origin and Lamport timestamp.</summary>
/// <param name="Replica">Origin replica identity.</param>
/// <param name="Sequence">Monotonic origin sequence.</param>
/// <param name="Clock">Lamport timestamp, independent of wall clock.</param>
/// <param name="Key">Application entity key.</param>
/// <param name="Value">Opaque application value, or null for deletion.</param>
/// <param name="Deleted">Whether this change is a retained tombstone.</param>
[System.Diagnostics.DebuggerDisplay("{Key}: {Clock}")]
public sealed record SyncChange(Guid Replica, long Sequence, long Clock, string Key, string? Value, bool Deleted)
{
    /// <summary>Gets the stable idempotency key.</summary>
    public string Id => $"{Replica:N}:{Sequence.ToString(CultureInfo.InvariantCulture)}";
}
