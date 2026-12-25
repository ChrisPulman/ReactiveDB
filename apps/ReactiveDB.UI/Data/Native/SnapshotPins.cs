// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Data.Native;

/// <summary>The pinned states of one database, newest first. Undo, comparison and versions share them.</summary>
/// <param name="time">Clock.</param>
internal sealed class SnapshotPins(TimeProvider time)
{
    /// <summary>Protects the list.</summary>
    private readonly Lock _gate = new();

    /// <summary>Pins, newest first.</summary>
    private readonly List<SnapshotPin> _pins = [];

    /// <summary>Gets the current pins, newest first.</summary>
    internal IReadOnlyList<SnapshotPin> Items
    {
        get
        {
            lock (_gate)
            {
                return [.. _pins];
            }
        }
    }

    /// <summary>Keeps a state readable until the pin is disposed.</summary>
    /// <param name="name">Name shown to the user.</param>
    /// <param name="snapshot">State to keep.</param>
    /// <returns>The pin.</returns>
    internal SnapshotPin Add(string name, DatabaseSnapshot snapshot)
    {
        var pin = new SnapshotPin(name, snapshot, time.GetUtcNow(), Remove);
        lock (_gate)
        {
            _pins.Insert(0, pin);
        }

        return pin;
    }

    /// <summary>Releases every pin.</summary>
    internal void Clear()
    {
        foreach (var pin in Items)
        {
            pin.Dispose();
        }
    }

    /// <summary>Forgets one pin.</summary>
    /// <param name="pin">Disposed pin.</param>
    private void Remove(SnapshotPin pin)
    {
        lock (_gate)
        {
            _ = _pins.Remove(pin);
        }
    }
}
