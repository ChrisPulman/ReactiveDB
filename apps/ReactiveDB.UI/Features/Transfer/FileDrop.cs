// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Features.Transfer;

/// <summary>Decides what happens to files that are dropped on the window.</summary>
internal static class FileDrop
{
    /// <summary>Opens databases. Offers to import data files when a database that accepts them is selected.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="paths">Dropped files and folders.</param>
    /// <returns>Completion of the action.</returns>
    internal static async Task AcceptAsync(AppShell shell, IReadOnlyList<string> paths)
    {
        var target = shell.Target;
        if (paths.Count == 0 || target.Session is not { CanImport: true } || HasDatabase(paths) || shell.Dialogs.IsOpen)
        {
            await shell.Sources.OpenPathsAsync(paths);
            return;
        }

        await ImportDialog.RunAsync(target, paths);
    }

    /// <summary>Reports whether a database is among the files.</summary>
    /// <param name="paths">Paths.</param>
    /// <returns>Whether one of them is a database.</returns>
    private static bool HasDatabase(IReadOnlyList<string> paths)
    {
        foreach (var path in paths)
        {
            var extension = Path.GetExtension(path);
            if (extension.Equals(SourceFactory.DatabaseExtension, StringComparison.OrdinalIgnoreCase) || SourceFactory.SqliteExtensions.Contains(extension))
            {
                return true;
            }
        }

        return false;
    }
}
