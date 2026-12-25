// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace ReactiveDB.UI.Shell;

/// <summary>Identifiers of commands that other parts of the application call.</summary>
internal static class CommandIds
{
    /// <summary>Renames a catalog entry. The key F2 runs it in the explorer.</summary>
    internal const string Rename = "rename";

    /// <summary>Shows the rows of the page as a tile on a dashboard.</summary>
    internal const string AddToDashboard = "dashboard-add";

    /// <summary>Removes a catalog entry. The key Delete runs it in the explorer.</summary>
    internal const string Drop = "drop";

    /// <summary>Opens a database or data file.</summary>
    internal const string OpenFile = "open-file";

    /// <summary>Creates a database file.</summary>
    internal const string NewDatabase = "new-database";

    /// <summary>Connects to a server.</summary>
    internal const string Connect = "connect";

    /// <summary>Opens the sample database.</summary>
    internal const string Sample = "sample";

    /// <summary>Opens an empty editor.</summary>
    internal const string NewQuery = "new-query";

    /// <summary>Writes a copy of a database to a new file.</summary>
    internal const string SaveCopy = "save-copy";

    /// <summary>Writes a consistent copy of a database.</summary>
    internal const string BackUp = "back-up";

    /// <summary>Imports a data file.</summary>
    internal const string Import = "import";

    /// <summary>Saves the rows of a query to a file.</summary>
    internal const string Export = "export";

    /// <summary>Reads the catalog of a source again.</summary>
    internal const string Refresh = "refresh";

    /// <summary>Opens the preferences.</summary>
    internal const string Settings = "settings";

    /// <summary>Opens the command palette.</summary>
    internal const string Palette = "palette";

    /// <summary>Shows or hides the explorer.</summary>
    internal const string Explorer = "explorer";
}
