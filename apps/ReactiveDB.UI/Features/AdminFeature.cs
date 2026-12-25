// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Features.Admin;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Admin;
using ReactiveDB.UI.Views.Admin;

namespace ReactiveDB.UI.Features;

/// <summary>Adds the overview of a source and its lists about storage, activity, versions, settings and accounts.</summary>
internal static class AdminFeature
{
    /// <summary>Position of the overview, which opens first.</summary>
    private const int First = 10;

    /// <summary>Sections with lists: identity, title, position, name of the command and its explanation.</summary>
    private static readonly (string Id, string Title, int Order, string Command, string Tip)[] Lists =
    [
        (AdminSections.Storage, "Storage", 40, "Show tables, indexes and space", "Sizes of tables and indexes, and indexes that are not needed"),
        (AdminSections.Activity, "Activity", 50, "Show activity", "Running work, sessions and locks"),
        (AdminSections.Backups, "Backups", 60, "Show backups", "Backups of a file, which can be checked and restored"),
        (AdminSections.Versions, "Versions", 65, "Show earlier versions", "Earlier versions and snapshots, which can be opened, compared and restored"),
        (AdminSections.Settings, "Settings", 70, "Show database settings", "Settings of the database with their meaning"),
        (AdminSections.Access, "Users", 80, "Show users and rights", "Accounts and what they may do"),
    ];

    /// <summary>Registers the sections and commands.</summary>
    /// <param name="shell">Application.</param>
    internal static void Register(AppShell shell)
    {
        // The counters start with the application, so that the first look at them shows what happened before.
        _ = EngineActivity.Shared;
        shell.SourceSections.Add(new(
            SectionIds.Overview,
            "Overview",
            First,
            static target => target is { Session: { } session, Item: null } && AdminProfiles.For(target.Shell, session) is not null,
            static context => OverviewSection.Create(context, AdminProfiles.For(context.Shell, context.Session)!)));
        foreach (var (id, title, order, command, tip) in Lists)
        {
            shell.SourceSections.Add(new(
                id,
                title,
                order,
                target => target is { Session: { } session, Item: null } && Has(target.Shell, session, id),
                context => ReportSection.Create(context, AdminProfiles.For(context.Shell, context.Session)!.Sections[id])));
            shell.Commands.Register(new AppCommand($"show-{id}", command, CommandGroup.Maintain, target => { _ = target.Shell.OpenSource(target.Source, id); })
            {
                Order = order,
                Tip = tip,
                NeedsSource = true,
                Accepts = session => Has(shell, session, id),
            });
        }
    }

    /// <summary>Reports whether a source has lists in a section.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="session">Source.</param>
    /// <param name="section">Section identity.</param>
    /// <returns>Whether it does.</returns>
    private static bool Has(AppShell shell, IDataSession session, string section) => AdminProfiles.For(shell, session)?.Sections.ContainsKey(section) == true;
}
