// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;

namespace ReactiveDB;

/// <summary>Projection, row range, and decoding limits for an ORC reader.</summary>
[DebuggerDisplay("Offset = {Offset}, Limit = {Limit}, MaximumDecodedStripeBytes = {MaximumDecodedStripeBytes}")]
public sealed record OrcReadOptions
{
    /// <summary>
    /// Gets the root column names to read in the requested order. Names must be unique and match exactly using ordinal comparison.
    /// If both projections are null, all columns are selected. An empty list returns rows with no columns.
    /// </summary>
    public IReadOnlyList<string>? Columns { get; init; }

    /// <summary>Gets nested paths of one to 64 ordinal struct names, in first-request order at each level.</summary>
    /// <remarks>
    /// Paths pass through list elements and map values, preserving map keys. A terminal name keeps its whole subtree.
    /// Dots are literal. Empty projections keep row counts. Duplicate paths, overlapping parent and child selections
    /// and simultaneous use of <see cref="Columns"/> are invalid. Both list levels are copied at reader creation.
    /// </remarks>
    public IReadOnlyList<IReadOnlyList<string>>? FieldPaths { get; init; }

    /// <summary>Gets the number of rows to skip. Defaults to zero and must be nonnegative.</summary>
    public long Offset { get; init; }

    /// <summary>Gets the maximum number of rows to return, or null for no limit. When specified, it must be nonnegative.</summary>
    public long? Limit { get; init; }

    /// <summary>Gets the maximum decoded stripe size in bytes. Must be positive and defaults to 64 MiB.</summary>
    public int MaximumDecodedStripeBytes { get; init; } = OrcFile.MaxStreamBytes;
}
