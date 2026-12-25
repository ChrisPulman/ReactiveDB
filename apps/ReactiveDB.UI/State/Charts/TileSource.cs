// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;

namespace ReactiveDB.UI.State.Charts;

/// <summary>Identifies the source of a tile without credentials.</summary>
/// <param name="Name">Display name.</param>
/// <param name="Adapter">Adapter name.</param>
/// <param name="Location">Location without credentials.</param>
internal sealed record TileSource(string Name, string Adapter, string Location)
{
    /// <summary>Describes an open source.</summary>
    /// <param name="session">Source.</param>
    /// <returns>Its identity.</returns>
    internal static TileSource Of(IDataSession session) => new(session.Name, session.Adapter, session.Location);

    /// <summary>Compares the identity with a source that was open before.</summary>
    /// <param name="recent">Earlier source.</param>
    /// <returns>Whether the tile belongs to it.</returns>
    internal bool Fits(RecentSource recent)
    {
        if (!recent.IsServer)
        {
            return recent.Location == Location;
        }

        var server = $"{recent.Location}:{recent.Port}";
        return recent.Adapter == Adapter && Location == (recent.Database.Length == 0 ? server : $"{server}/{recent.Database}");
    }

    /// <summary>Compares the identity with an open source.</summary>
    /// <param name="session">Source.</param>
    /// <returns>Whether the tile belongs to it.</returns>
    internal bool Fits(IDataSession session)
    {
        // Sources in memory have the same location. Only their names tell them apart.
        var isPlace = session is ProviderSession or LinkSession || Path.IsPathRooted(Location);
        return session.Location == Location && session.Adapter == Adapter && (isPlace || session.Name == Name);
    }
}
