// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Shell;

/// <summary>Sections of menus, the command palette and the shortcut list, in display order.</summary>
internal enum CommandGroup
{
    /// <summary>Opens the entry itself.</summary>
    Open = 0,

    /// <summary>Creates databases.</summary>
    New = 1,

    /// <summary>Opens databases, files and servers.</summary>
    Sources = 2,

    /// <summary>Writes and runs SQL.</summary>
    Query = 3,

    /// <summary>Adds, changes and removes rows.</summary>
    Rows = 4,

    /// <summary>Explores and summarizes data.</summary>
    Analyze = 5,

    /// <summary>Creates and changes tables and other objects.</summary>
    Design = 6,

    /// <summary>Imports, exports and copies data.</summary>
    Transfer = 7,

    /// <summary>Looks after databases.</summary>
    Maintain = 8,

    /// <summary>Works with names and definitions.</summary>
    Names = 9,

    /// <summary>Manages open pages.</summary>
    Pages = 10,

    /// <summary>Changes the window.</summary>
    View = 11,

    /// <summary>Changes preferences and explains the application.</summary>
    Help = 12,

    /// <summary>Closes sources.</summary>
    Close = 13,
}
