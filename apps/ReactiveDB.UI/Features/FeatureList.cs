// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Features;

/// <summary>Registers every feature. A new feature needs one line here.</summary>
internal static class FeatureList
{
    /// <summary>Registers the commands of every feature.</summary>
    /// <param name="shell">Application.</param>
    internal static void Register(AppShell shell)
    {
        SourcesFeature.Register(shell);
        TablesFeature.Register(shell);
        TableDataFeature.Register(shell);
        DesignFeature.Register(shell);
        QueriesFeature.Register(shell);
        GuidesFeature.Register(shell);
        FilesFeature.Register(shell);
        WebFeature.Register(shell);
        TransferFeature.Register(shell);
        AdminFeature.Register(shell);
        ModelFeature.Register(shell);
        MaintenanceFeature.Register(shell);
        ChartsFeature.Register(shell);
        DashboardFeature.Register(shell);
        LinksFeature.Register(shell);
        PreferencesFeature.Register(shell);
        ShellCommands.Register(shell);
    }
}
