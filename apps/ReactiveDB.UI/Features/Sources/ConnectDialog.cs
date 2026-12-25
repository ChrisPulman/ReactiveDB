// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Features.Sources;

/// <summary>Opens the connection form from other parts of the application.</summary>
internal static class ConnectDialog
{
    /// <summary>Asks for the details of a server or database link and connects to it.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="recent">Known details, or null for a new server.</param>
    /// <returns>Completion of the dialog.</returns>
    internal static Task ShowAsync(AppShell shell, RecentSource? recent) =>
        recent is not null && shell.Sources.Reconnect is { } reconnect ? reconnect(recent) : shell.Commands.RunAsync(CommandIds.Connect);
}
