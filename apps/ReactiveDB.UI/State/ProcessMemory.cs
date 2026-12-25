// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Diagnostics.CodeAnalysis;
using System.Runtime;
using System.Runtime.CompilerServices;

namespace ReactiveDB.UI.State;

/// <summary>The memory of this process.</summary>
[SuppressMessage(
    "Performance",
    "PSH1021:An explicit GC.Collect forces collection the runtime tunes itself",
    Justification = "Accepted by the maintainer for the clean-up after large work: the runtime keeps gigabytes of a closed database otherwise, and no runtime setting changes that.")]
internal sealed class ProcessMemory : IObjectMemory
{
    /// <inheritdoc/>
    public long Used => GC.GetTotalMemory(false);

    /// <inheritdoc/>
    public long Finished => Math.Max(GC.GetGCMemoryInfo(GCKind.Background).Index, GC.GetGCMemoryInfo(GCKind.FullBlocking).Index);

    /// <inheritdoc/>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public void Collect() => GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, false, false);

    /// <inheritdoc/>
    public void Compact()
    {
        GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, true, true);
    }
}
