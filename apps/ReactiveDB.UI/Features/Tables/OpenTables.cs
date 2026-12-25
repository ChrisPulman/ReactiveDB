// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Features.Tables;

/// <summary>Keeps the rows on open pages up to date with what the user does elsewhere in the application.</summary>
internal static class OpenTables
{
    /// <summary>Reads the visible rows of a source again after a command changed them. Unsaved changes stay.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Changed source.</param>
    /// <returns>Completion of the requests.</returns>
    internal static async Task RefreshAsync(AppShell shell, IDataSession session)
    {
        foreach (var page in (IPage[])[.. shell.Pages.Items])
        {
            if (page is SectionPage { Current: DataSection section } && ReferenceEquals(section.Session, session))
            {
                await section.RefreshAsync();
            }
        }
    }
}
