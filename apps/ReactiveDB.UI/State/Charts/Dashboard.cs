// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State.Charts;

/// <summary>A named list of tiles, which is also the content of a dashboard file.</summary>
/// <param name="Name">Display name.</param>
/// <param name="Tiles">Tiles in reading order.</param>
internal sealed record Dashboard(string Name, IReadOnlyList<DashboardTile> Tiles)
{
    /// <summary>Extension of a dashboard file.</summary>
    internal const string Extension = ".json";

    /// <summary>Longest name, which is also a part of a file name.</summary>
    internal const int LongestName = 60;

    /// <summary>Corrects values that only a changed file can hold, so that the board can show them.</summary>
    /// <returns>The dashboard with a usable name, and with tiles that have an identity of their own and values inside the limits.</returns>
    internal Dashboard Repair()
    {
        var name = Name.Trim();
        name = name.Length > LongestName ? name[..LongestName].TrimEnd() : name;
        var tiles = new List<DashboardTile>(Tiles.Count);
        var ids = new HashSet<string>(StringComparer.Ordinal) { string.Empty };
        foreach (var tile in Tiles)
        {
            var isNew = ids.Add(tile.Id);
            tiles.Add(tile.Resize(tile.Width, tile.Height) with
            {
                Id = isNew ? tile.Id : DashboardTile.NewId(),
                Kind = Enum.IsDefined(tile.Kind) ? tile.Kind : TileKind.Table,
                Seconds = Math.Clamp(tile.Seconds, DashboardTile.FewestSeconds, DashboardTile.MostSeconds),
            });
        }

        return new(name.Length == 0 ? DashboardStore.FirstName : name, tiles);
    }

    /// <summary>Adds a tile, or replaces the one with the same identity.</summary>
    /// <param name="tile">Tile.</param>
    /// <returns>The changed dashboard.</returns>
    internal Dashboard With(DashboardTile tile)
    {
        var tiles = new List<DashboardTile>(Tiles);
        var index = tiles.FindIndex(entry => entry.Id == tile.Id);
        if (index < 0)
        {
            tiles.Add(tile);
        }
        else
        {
            tiles[index] = tile;
        }

        return this with { Tiles = tiles };
    }

    /// <summary>Removes a tile.</summary>
    /// <param name="id">Identity.</param>
    /// <returns>The changed dashboard.</returns>
    internal Dashboard Without(string id)
    {
        var tiles = new List<DashboardTile>(Tiles);
        _ = tiles.RemoveAll(entry => entry.Id == id);
        return this with { Tiles = tiles };
    }

    /// <summary>Moves a tile to another place in the reading order.</summary>
    /// <param name="id">Identity.</param>
    /// <param name="index">New position. It is limited to the present tiles.</param>
    /// <returns>The changed dashboard.</returns>
    internal Dashboard Move(string id, int index)
    {
        var tiles = new List<DashboardTile>(Tiles);
        var from = tiles.FindIndex(entry => entry.Id == id);
        if (from < 0)
        {
            return this;
        }

        var tile = tiles[from];
        tiles.RemoveAt(from);
        tiles.Insert(Math.Clamp(index, 0, tiles.Count), tile);
        return this with { Tiles = tiles };
    }

    /// <summary>Finds the position of a tile.</summary>
    /// <param name="id">Identity.</param>
    /// <returns>The position, or minus one.</returns>
    internal int IndexOf(string id)
    {
        for (var index = 0; index < Tiles.Count; index++)
        {
            if (Tiles[index].Id == id)
            {
                return index;
            }
        }

        return -1;
    }
}
