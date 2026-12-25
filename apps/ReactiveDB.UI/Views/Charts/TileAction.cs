// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Views.Charts;

/// <summary>What a person can do with a tile.</summary>
internal enum TileAction
{
    /// <summary>Changes the title, source or query.</summary>
    Edit = 0,

    /// <summary>Opens the query in an editor.</summary>
    Open = 1,

    /// <summary>Runs the query now.</summary>
    Refresh = 2,

    /// <summary>Exchanges the tile with the one before it.</summary>
    Earlier = 3,

    /// <summary>Exchanges the tile with the one after it.</summary>
    Later = 4,

    /// <summary>Adds a column to the width.</summary>
    Wider = 5,

    /// <summary>Removes a column from the width.</summary>
    Narrower = 6,

    /// <summary>Adds a row to the height.</summary>
    Taller = 7,

    /// <summary>Removes a row from the height.</summary>
    Shorter = 8,

    /// <summary>Removes the tile from the dashboard.</summary>
    Remove = 9,

    /// <summary>Opens the source of the tile.</summary>
    Connect = 10,
}
