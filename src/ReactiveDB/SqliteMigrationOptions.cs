// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB;

/// <summary>Controls typed snapshot transfer. Atomic publication is the default.</summary>
[System.Diagnostics.DebuggerDisplay("Atomic = {Atomic}, BatchRows = {BatchRows}")]
public sealed record SqliteMigrationOptions
{
    /// <summary>Gets the maximum number of converted rows retained in the transfer buffer.</summary>
    public int BatchRows { get; init; } = 4096;

    /// <summary>Gets whether all batches share one destination transaction.</summary>
    public bool Atomic { get; init; } = true;

    /// <summary>Gets whether to append to an existing typed table rather than create one.</summary>
    public bool Append { get; init; }

    /// <summary>Gets the expected source count, when known. A mismatch throws before the final commit.</summary>
    public long? ExpectedRows { get; init; }

    /// <summary>Gets the expected width of each physical, named or projected record, when known.</summary>
    public int? ExpectedColumns { get; init; }
}
