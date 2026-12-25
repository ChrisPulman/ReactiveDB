// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using System.Runtime.InteropServices;
using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.State.Model;

/// <summary>Keeps the diagrams of every source that was open since the application started.</summary>
internal sealed class DiagramMemories
{
    /// <summary>Memories by source.</summary>
    private readonly Dictionary<(string Adapter, string Location, string Name), DiagramMemory> _sources = [];

    /// <summary>Finds what was arranged for a source. A database file that is opened again has the same memory.</summary>
    /// <param name="session">Source.</param>
    /// <returns>The memory.</returns>
    internal DiagramMemory Of(IDataSession session)
    {
        var key = (session.Adapter, session.Location, session.Name);
        ref var memory = ref CollectionsMarshal.GetValueRefOrAddDefault(_sources, key, out _);
        return memory ??= new();
    }
}
