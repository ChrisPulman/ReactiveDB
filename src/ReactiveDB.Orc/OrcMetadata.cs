// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Collections.ObjectModel;
using System.Diagnostics;

namespace ReactiveDB;

/// <summary>Validated ORC file footer.</summary>
/// <param name="RowCount">Total rows.</param>
/// <param name="Stripes">Stripe boundaries.</param>
/// <param name="Types">Preorder schema types.</param>
[DebuggerDisplay("{ToString(),nq}")]
public sealed record OrcMetadata(ulong RowCount, IReadOnlyList<OrcStripe> Stripes, IReadOnlyList<OrcType> Types)
{
    /// <summary>Gets the calendar used for encoded date and timestamp values.</summary>
    public OrcCalendar Calendar { get; init; }

    /// <summary>Gets the optional writer implementation identifier.</summary>
    public uint? WriterId { get; init; }

    /// <summary>Gets the optional number of rows between row index entries.</summary>
    public uint? RowIndexStride { get; init; }

    /// <summary>Gets the optional writer software version.</summary>
    public string? SoftwareVersion { get; init; }

    /// <summary>Gets file-level user metadata by name.</summary>
    public IReadOnlyDictionary<string, ReadOnlyMemory<byte>> UserMetadata { get; init; } = ReadOnlyDictionary<string, ReadOnlyMemory<byte>>.Empty;

    /// <summary>Gets available column statistics in physical preorder.</summary>
    public IReadOnlyList<OrcColumnStatistics> Statistics { get; init; } = [];
}
