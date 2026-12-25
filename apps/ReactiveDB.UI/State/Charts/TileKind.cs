// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.State.Charts;

/// <summary>How a tile shows its rows.</summary>
internal enum TileKind
{
    /// <summary>One large number with its trend.</summary>
    Number = 0,

    /// <summary>A chart.</summary>
    Chart = 1,

    /// <summary>A small grid.</summary>
    Table = 2,
}
