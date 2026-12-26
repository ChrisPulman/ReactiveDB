// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data.Admin;

namespace ReactiveDB.UI.Views.Admin;

/// <summary>Runs what the user selects in a part of an overview.</summary>
internal interface IOverviewActions
{
    /// <summary>Gives the keyboard to the first command of the page.</summary>
    void Focus();

    /// <summary>Shows a complete list in its section.</summary>
    /// <param name="report">Identity of the list.</param>
    void ShowReport(string report);

    /// <summary>Selects the title of a command for the source.</summary>
    /// <param name="command">Command identity.</param>
    /// <returns>The title, or null when the command cannot run here.</returns>
    string? TitleOf(string command);

    /// <summary>Runs a command on the source.</summary>
    /// <param name="command">Command identity.</param>
    void RunCommand(string command);

    /// <summary>Runs an action on a row.</summary>
    /// <param name="action">Action.</param>
    /// <param name="row">Row.</param>
    void Run(AdminAction action, AdminRow row);
}
