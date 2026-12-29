// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;

namespace ReactiveDB.Sync;

/// <summary>Facts about the retained history that edits and transfers need, so that they do not read all changes.</summary>
[System.Diagnostics.DebuggerDisplay("Clock = {Clock}, Origins = {Origins.Count}")]
internal sealed class SyncHistory
{
    /// <summary>Gets the held sequences by replica.</summary>
    internal Dictionary<Guid, SyncOrigin> Origins { get; } = [];

    /// <summary>Gets the largest clock.</summary>
    internal long Clock { get; private set; }

    /// <summary>Records a committed change.</summary>
    /// <param name="change">Change that is not recorded yet.</param>
    internal void Add(SyncChange change)
    {
        Clock = Math.Max(Clock, change.Clock);
        ref var origin = ref CollectionsMarshal.GetValueRefOrAddDefault(Origins, change.Replica, out _);
        origin ??= new();
        origin.Add(change.Sequence);
    }
}
