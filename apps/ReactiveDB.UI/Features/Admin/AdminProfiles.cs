// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Views.Admin;

namespace ReactiveDB.UI.Features.Admin;

/// <summary>Selects the administration that suits a source.</summary>
internal static class AdminProfiles
{
    /// <summary>Creates the administration of a source.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Source.</param>
    /// <returns>Overview, lists and commands, or null when the source has none.</returns>
    internal static AdminProfile? For(AppShell shell, IDataSession session) => session switch
    {
        NativeSession native => NativeAdmin.Create(shell, native),
        ProviderSession provider => ServerAdmin.Create(shell, provider),
        FileSession files => FileAdmin.Create(files),
        _ => null,
    };
}
