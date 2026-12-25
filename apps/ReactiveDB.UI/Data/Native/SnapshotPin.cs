// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Native;

/// <summary>A named state of a database that stays readable after later changes. Disposing it lets old rows leave memory.</summary>
internal sealed class SnapshotPin : IDisposable
{
    /// <summary>Removes the pin from its list, or null after that.</summary>
    private Action<SnapshotPin>? _release;

    /// <summary>Initializes a new instance of the <see cref="SnapshotPin"/> class.</summary>
    /// <param name="name">Name shown to the user.</param>
    /// <param name="snapshot">Pinned state.</param>
    /// <param name="created">Time of the pin.</param>
    /// <param name="release">Removes the pin from its list.</param>
    internal SnapshotPin(string name, DatabaseSnapshot snapshot, DateTimeOffset created, Action<SnapshotPin> release)
    {
        Name = name;
        Snapshot = snapshot;
        Created = created;
        _release = release;
    }

    /// <summary>Gets the name shown to the user.</summary>
    internal string Name { get; }

    /// <summary>Gets the pinned state.</summary>
    internal DatabaseSnapshot Snapshot { get; }

    /// <summary>Gets the time of the pin.</summary>
    internal DateTimeOffset Created { get; }

    /// <inheritdoc/>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public void Dispose() => Interlocked.Exchange(ref _release, null)?.Invoke(this);
}
