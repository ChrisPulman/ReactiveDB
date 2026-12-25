// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Shell;

/// <summary>Asks which open source a command should use.</summary>
internal static class SourcePicker
{
    /// <summary>Shows the sources.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="command">Command name.</param>
    /// <param name="sessions">Suitable sources.</param>
    /// <returns>The source, or null when canceled.</returns>
    internal static async Task<IDataSession?> ChooseAsync(AppShell shell, string command, IReadOnlyList<IDataSession> sessions)
    {
        IDataSession? chosen = null;
        var entries = new List<PaletteEntry>(sessions.Count);
        foreach (var session in sessions)
        {
            entries.Add(new(session.Name, $"{session.Adapter}, {session.Location}", Icons.Database, () =>
            {
                chosen = session;
                return Task.CompletedTask;
            }));
        }

        if (await CommandPalette.ChooseAsync(shell, $"{command.TrimEnd('…')}: choose a source", entries) is { } entry)
        {
            await entry.Run();
        }

        return chosen;
    }
}
