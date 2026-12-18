// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace ReactiveDB.Benchmarks.EndToEnd;

/// <summary>Row count and checksum of a consumed result.</summary>
/// <param name="Rows">Consumed rows.</param>
/// <param name="Checksum">Wrapping sum of row contributions; ordered results also mix the row position.</param>
[DebuggerDisplay("Rows = {Rows}, Checksum = {Checksum}")]
public readonly record struct ResultDigest(long Rows, long Checksum)
{
    /// <summary>Adds an unordered row.</summary>
    /// <param name="contribution">Row contribution.</param>
    /// <returns>Updated digest.</returns>
    public ResultDigest Add(long contribution) => new(Rows + 1, unchecked(Checksum + contribution));

    /// <summary>Adds a row whose position is part of the expected result.</summary>
    /// <param name="position">Zero-based output position.</param>
    /// <param name="contribution">Row contribution.</param>
    /// <returns>Updated digest.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public ResultDigest AddOrdered(long position, long contribution) => Add(EndToEndDataset.Mix(position, contribution));
}
