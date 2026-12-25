// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Tests.Shell;

/// <summary>Ways in which a person starts something.</summary>
public enum StartWay
{
    /// <summary>Keys of the command.</summary>
    Shortcut = 0,

    /// <summary>Entry of a menu that is clicked.</summary>
    MenuClick = 1,

    /// <summary>Entry of a menu that is reached with the arrow keys.</summary>
    MenuKeys = 2,

    /// <summary>Entry of the menu of an explorer row that is clicked.</summary>
    ContextMenuClick = 3,

    /// <summary>Entry of the menu of an explorer row that is reached with the arrow keys.</summary>
    ContextMenuKeys = 4,

    /// <summary>Entry of the palette that is clicked.</summary>
    PaletteClick = 5,

    /// <summary>Text in the palette and the Enter key.</summary>
    PaletteKeys = 6,

    /// <summary>Double-click in the explorer.</summary>
    DoubleClick = 7,

    /// <summary>Enter key in the explorer.</summary>
    ExplorerEnter = 8,

    /// <summary>Button that is clicked.</summary>
    ButtonClick = 9,

    /// <summary>Button and the space bar.</summary>
    ButtonSpace = 10,

    /// <summary>Button and the Enter key.</summary>
    ButtonEnter = 11,

    /// <summary>Large button of the start page.</summary>
    Tile = 12,

    /// <summary>File that is dropped on the window.</summary>
    Drop = 13,

    /// <summary>Second start of the application that hands over a file.</summary>
    SecondStart = 14,
}
