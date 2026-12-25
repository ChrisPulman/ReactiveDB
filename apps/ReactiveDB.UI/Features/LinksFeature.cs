// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Links;
using ReactiveDB.UI.Features.Links;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Links;
using ReactiveUI.Primitives;

namespace ReactiveDB.UI.Features;

/// <summary>Shares ReactiveDB databases with other people and programs, and uses databases that others share.</summary>
internal sealed class LinksFeature
{
    /// <summary>Position of the section on the page of a source.</summary>
    private const int SectionOrder = 80;

    /// <summary>Position of commands after the usual ones of their group.</summary>
    private const int LaterOrder = 20;

    /// <summary>Shared parts of the application.</summary>
    private readonly AppShell _shell;

    /// <summary>Certificates, shared databases and saved connections.</summary>
    private readonly LinkCenter _center;

    /// <summary>Initializes a new instance of the <see cref="LinksFeature"/> class.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="center">Certificates, shared databases and saved connections.</param>
    private LinksFeature(AppShell shell, LinkCenter center)
    {
        _shell = shell;
        _center = center;
    }

    /// <summary>Registers the section and the commands.</summary>
    /// <param name="shell">Application.</param>
    internal static void Register(AppShell shell)
    {
        var center = new LinkCenter(shell.Settings.Folder is { } folder ? Path.Combine(folder, LinkCenter.FolderName) : null);
        var feature = new LinksFeature(shell, center);
        shell.SourceSections.Add(new(ShareSection.Id, "Share", SectionOrder, static target => target.Session is NativeSession, context => new ShareSection(context, center)));
        shell.Sources.Guards.Add(feature.CanCloseAsync);
        shell.Sources.Endings.Add(center.CloseAsync);
        _ = shell.Closing.Subscribe(_ => center.Dispose());
        _ = shell.Sources.Added.Subscribe(session => _ = feature.ResumeAsync(session));
        feature.RegisterShare();
        feature.RegisterUse();
        shell.Sources.Openers.Add(feature.OpenInvitationAsync);
        var others = shell.Sources.Reconnect;
        shell.Sources.Reconnect = recent => recent.Adapter == LinkSources.Adapter ? feature.ReconnectAsync(recent) : others?.Invoke(recent) ?? Task.CompletedTask;
    }

    /// <summary>Shows the section and asks for the first settings.</summary>
    /// <param name="target">Database.</param>
    /// <returns>Completion of the form.</returns>
    private static Task ShareAsync(CommandTarget target) => Section(target) is { } section ? section.SetUpAsync() : Task.CompletedTask;

    /// <summary>Shares a table or the SQL of a page.</summary>
    /// <param name="target">Table or page.</param>
    /// <returns>Completion of the form.</returns>
    private static Task ShareOperationAsync(CommandTarget target)
    {
        var start = target.Page is { Session: { } session } page && session == target.Session && OperationStart.Of(page) is { } query && (target.Relation is null || page.Item == target.Item)
            ? query
            : new(target.Name, target.Source.SelectSql(target.Relation!).TrimEnd().TrimEnd(';'));
        return Section(target) is { } section ? section.AddAsync(start) : Task.CompletedTask;
    }

    /// <summary>Opens the section of a database.</summary>
    /// <param name="target">Database.</param>
    /// <returns>The section, or null.</returns>
    private static ShareSection? Section(CommandTarget target) => target.Shell.OpenSource(target.Source, ShareSection.Id)?.Current as ShareSection;

    /// <summary>Reports whether the selected operation changes the shared database.</summary>
    /// <param name="target">Operation.</param>
    /// <returns>Whether it is a command.</returns>
    private static bool IsCommand(CommandTarget target) => target.Session is LinkSession session && session.Find(target.Name) is { IsCommand: true };

    /// <summary>Runs an operation. A command asks first.</summary>
    /// <param name="target">Operation.</param>
    /// <returns>Completion of the command, or of opening the page of a query.</returns>
    private static async Task RunOperationAsync(CommandTarget target)
    {
        var (shell, session, item) = (target.Shell, (LinkSession)target.Source, target.Item!);
        if (!IsCommand(target))
        {
            var key = PageKey.Of(OperationPage.Kind, session, item);
            shell.Pages.Open(key, () => new OperationPage(shell, session, item, key), session).Run();
            return;
        }

        var description = session.Find(item.Name)?.Description is { Length: > 0 } text ? $"{text}{Environment.NewLine}{Environment.NewLine}" : string.Empty;
        if (!await shell.Dialogs.ConfirmAsync($"Run {item.Name}?", $"{description}This changes {session.Name} for everybody who uses it, and it cannot be undone here.", "Run command", true))
        {
            return;
        }

        var (succeeded, result) = await shell.Work.RunAsync($"Running {item.Name} on {session.Name}", token => session.RunAsync(item.Name, token));
        if (succeeded)
        {
            shell.Work.Report($"{item.Name} changed {StatusText.Rows(result!.Affected)} of {session.Name}.");
        }
    }

    /// <summary>Registers the commands for the owner of a database.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void RegisterShare() => _shell.Commands.Register(
        new AppCommand("share", "Share this database…", CommandGroup.Maintain, ShareAsync)
        {
            Order = LaterOrder,
            Tip = "Let other people and programs run queries and commands that you choose",
            NeedsSource = true,
            Accepts = static session => session is NativeSession,
            Places = CommandPlaces.SourceMenu,
            Roles = StartRoles.Maintain,
        },
        new AppCommand("share-operation", "Share this with others…", CommandGroup.Maintain, ShareOperationAsync)
        {
            Order = LaterOrder,
            Tip = "Make this query or table an operation of the shared database",
            NeedsSource = true,
            Accepts = static session => session is NativeSession,
            Applies = static target => target.Relation is not null || OperationStart.Of(target.Page) is not null,
            Requirement = "Open a query, or select a table first.",
            Places = CommandPlaces.PageMenu | CommandPlaces.RelationMenu,
        },
        new AppCommand("stop-sharing", "Stop sharing this database", CommandGroup.Maintain, StopAsync)
        {
            Order = LaterOrder,
            TitleFor = static target => target.Session is { } session ? $"Stop sharing {session.Name}" : "Stop sharing this database",
            Tip = "Close the connections of every client",
            NeedsSource = true,
            Accepts = static session => session is NativeSession,
            Applies = target => target.Session is { } session && _center.FindRunning(session) is not null,
            Requirement = "This database is not shared now.",
            Places = CommandPlaces.SourceMenu,
        },
        new AppCommand("forget-sharing", "Forget how this database is shared…", CommandGroup.Maintain, ForgetAsync)
        {
            Order = LaterOrder,
            Tip = "Delete the shared operations and the list of clients from the settings of this computer",
            NeedsSource = true,
            Accepts = static session => session is NativeSession,
            Places = CommandPlaces.ToolsMenu,
        });

    /// <summary>Registers the commands for the users of a shared database.</summary>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void RegisterUse() => _shell.Commands.Register(
        new AppCommand("connect-shared", "Connect to a shared database…", CommandGroup.Sources, _ => LinkSources.ConnectAsync(_shell, _center))
        {
            Order = 1,
            Tip = "Use queries and commands that somebody shares, with an invitation file or certificates",
            Places = CommandPlaces.OpenMenu,
        },
        new AppCommand("forget-shared", "Forget a remembered connection…", CommandGroup.Sources, _ => LinkSources.ForgetAsync(_shell, _center))
        {
            Order = LaterOrder,
            Tip = "Delete the certificate of a shared database from this computer",
            Places = CommandPlaces.OpenMenu,
        },
        new AppCommand("run-operation", "Run this operation", CommandGroup.Open, RunOperationAsync)
        {
            TitleFor = static target => IsCommand(target) ? $"Run {target.Name}…" : $"Run {target.Name}",
            Tip = "Run a query or command of the shared database",
            NeedsSource = true,
            Accepts = static session => session is LinkSession,
            Applies = static target => target.Item is { Kind: CatalogKind.Operation },
            Requirement = "Select an operation of a shared database first.",
            Places = CommandPlaces.ObjectMenu | CommandPlaces.Activate,
        });

    /// <summary>Stops sharing a database.</summary>
    /// <param name="target">Database.</param>
    /// <returns>Completion after the connections closed.</returns>
    private Task StopAsync(CommandTarget target) =>
        _center.FindRunning(target.Source) is { } database ? ShareForms.StopAsync(new(_shell, _center, database)) : Task.CompletedTask;

    /// <summary>Forgets how a database is shared.</summary>
    /// <param name="target">Database.</param>
    /// <returns>Completion of the change.</returns>
    private async Task ForgetAsync(CommandTarget target)
    {
        var session = target.Source;
        var database = await Task.Run(() => _center.For(session));
        if (database.Definition.Value is { IsSetUp: false, Operations.Count: 0 })
        {
            await _shell.Dialogs.MessageAsync($"{session.Name} was never shared", "There is nothing to forget.");
            return;
        }

        await ShareForms.ForgetAsync(new(_shell, _center, database));
    }

    /// <summary>Asks before a shared database closes.</summary>
    /// <param name="session">Source.</param>
    /// <returns>Whether it can close.</returns>
    private async Task<bool> CanCloseAsync(IDataSession session)
    {
        if (_center.FindRunning(session) is not { } database)
        {
            return true;
        }

        var text = $"{ShareForms.Consequence(database.Connected)} Closing the database also stops sharing it.";
        return await _shell.Dialogs.ConfirmAsync($"Stop sharing {session.Name}?", text, "Stop sharing and close", true);
    }

    /// <summary>Reports whether a source is still open.</summary>
    /// <param name="session">Source.</param>
    /// <returns>Whether it is in the list of open sources.</returns>
    private bool IsOpen(IDataSession session)
    {
        foreach (var open in _shell.Sources.Items)
        {
            if (open == session)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Shares an opened database again when its owner wants that.</summary>
    /// <param name="session">Opened source.</param>
    /// <returns>Completion after clients can connect.</returns>
    private async Task ResumeAsync(IDataSession session)
    {
        if (session is not NativeSession { File: not null })
        {
            return;
        }

        var database = await Task.Run(() => _center.For(session));
        if (!IsOpen(session))
        {
            // The database was closed in the meantime.
            await _center.CloseAsync(session);
            return;
        }

        if (database.Problem is { } problem)
        {
            _shell.Work.Report(new InvalidOperationException(problem));
        }
        else if (database.Definition.Value is { IsSetUp: true, StartsWithDatabase: true } definition)
        {
            _ = await new ShareScope(_shell, _center, database).RunAsync($"Starting to share {session.Name}", $"{session.Name} is shared on port {definition.Port}.", database.StartAsync);
        }
    }

    /// <summary>Opens a remembered connection.</summary>
    /// <param name="recent">Recent source.</param>
    /// <returns>Completion of the connection.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private Task ReconnectAsync(RecentSource recent) => LinkSources.OpenAsync(_shell, _center, recent);

    /// <summary>Opens an invitation file, for example after a double-click.</summary>
    /// <param name="path">File.</param>
    /// <returns>Whether the file is an invitation.</returns>
    private async Task<bool> OpenInvitationAsync(string path)
    {
        if (!path.EndsWith(LinkInvitationFile.Extension, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        await LinkSources.ConnectAsync(_shell, _center, path);
        return true;
    }
}
