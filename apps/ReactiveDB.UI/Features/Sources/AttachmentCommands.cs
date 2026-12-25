// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Native;
using ReactiveDB.UI.Features.Transfer;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Sources;
using ReactiveDB.UI.Views;
using ReactiveUI.Primitives;

namespace ReactiveDB.UI.Features.Sources;

/// <summary>Attaches databases to an open ReactiveDB database, so that one query can use the tables of all of them.</summary>
/// <param name="shell">Application.</param>
/// <param name="opener">Opens ReactiveDB files.</param>
/// <param name="memory">Remembered facts about files.</param>
/// <param name="combined">Combined sources, which can use attached databases.</param>
internal sealed class AttachmentCommands(AppShell shell, DatabaseOpener opener, SourceMemory memory, CombineCommands combined)
{
    /// <summary>Command of another feature that copies tables.</summary>
    private const string CopyCommand = "copy-tables";

    /// <summary>Command that attaches a database.</summary>
    private const string AttachCommand = "attach-database";

    /// <summary>Position of the commands that attach databases.</summary>
    private const int AttachOrder = 4;

    /// <summary>In place of a number of keys and clicks when the user was busy with something else from the start.</summary>
    private const long Busy = -1;

    /// <summary>Source field.</summary>
    private const string Origin = "origin";

    /// <summary>File field.</summary>
    private const string Target = "file";

    /// <summary>Name field.</summary>
    private const string Alias = "alias";

    /// <summary>Read-only field.</summary>
    private const string Protects = "protects";

    /// <summary>Restore field.</summary>
    private const string Restores = "restores";

    /// <summary>Location field of a new database.</summary>
    private const string InMemory = "memory";

    /// <summary>Extension and name of ReactiveDB files.</summary>
    private static readonly (string Name, string[] Extensions) FileType = ("ReactiveDB database", [SourceFactory.DatabaseExtension]);

    /// <summary>Registers the commands and restores attachments when a database opens.</summary>
    internal void Register()
    {
        _ = shell.Sources.Added.Subscribe(session => _ = RestoreAsync(session));
        shell.Sources.Closing.Add(CanReleaseAsync);
        shell.Sources.Leaving.Add(ReleaseAsync);
        shell.Commands.Register(
            new AppCommand(AttachCommand, "Attach a database…", CommandGroup.Sources, target => AttachAsync((NativeSession)target.Source))
            {
                Order = AttachOrder,
                Tip = "Use the tables of another ReactiveDB database in the same queries",
                NeedsSource = true,
                Accepts = static session => session is NativeSession,
                Places = CommandPlaces.SourceMenu,
            },
            new AppCommand("attach-new", "Attach a new database…", CommandGroup.Sources, target => AttachNewAsync((NativeSession)target.Source))
            {
                Order = AttachOrder,
                Tip = "Create an empty database and attach it",
                NeedsSource = true,
                Accepts = static session => session is NativeSession,
                Places = CommandPlaces.SourceMenu,
            },
            new AppCommand("detach-database", "Detach a database…", CommandGroup.Close, DetachAsync)
            {
                TitleFor = static target => target.Item is { Kind: CatalogKind.Database, Name: var alias } ? $"Detach {alias}" : "Detach a database…",
                Tip = "Remove an attached database from this source. Its file stays",
                NeedsSource = true,
                Accepts = static session => session is NativeSession { Attachments.Items.Count: not 0 },
                Places = CommandPlaces.DatabaseMenu,
            },
            new AppCommand("keep-attached", "Attach again when the source opens", CommandGroup.Sources, Keep)
            {
                TitleFor = target => IsKept(target) ? "Do not attach again automatically" : $"Attach again when {target.Session?.Name} opens",
                Tip = "Choose whether this database is attached again automatically",
                NeedsSource = true,
                Applies = static target => target is { Session: NativeSession { Store.Path: not null, IsCopy: false } session, Item: { Kind: CatalogKind.Database, Name: var alias } }
                    && session.Attachments.Items.GetValueOrDefault(alias)?.Store.Path is not null,
                Places = CommandPlaces.DatabaseMenu,
            },
            new AppCommand("copy-tables-from", "Copy tables from another source…", CommandGroup.Transfer, CopyFromAsync)
            {
                Order = AttachOrder,
                Tip = "Choose another open source and copy its tables",
                NeedsSource = true,
                Accepts = static session => session.CanImport,
                Applies = static target => target.Shell.Commands.Find(CopyCommand) is not null && target.Shell.Sources.Items.Count > 1,
                Places = CommandPlaces.SourceMenu,
            });
    }

    /// <summary>Attaches the databases again that were attached when a database was used last.</summary>
    /// <param name="source">Opened source.</param>
    /// <returns>Completion after the explorer shows them.</returns>
    internal async Task RestoreAsync(IDataSession source)
    {
        if (source is not NativeSession { Store.Path: not null, IsCopy: false } session || memory.Find(session.Location).Attachments is not { Count: not 0 } saved)
        {
            return;
        }

        // The user can be typing in a page since the source was opened, or start while its attachments are opened.
        var inputs = shell.Sources.MovesKeyboard ? shell.Inputs : Busy;
        var attached = new List<string>(saved.Count);
        var missing = new List<SavedAttachment>();
        foreach (var item in saved)
        {
            if (session.Attachments.Items.ContainsKey(item.Alias))
            {
                continue;
            }

            if (!await Task.Run(() => File.Exists(item.Path)))
            {
                missing.Add(item);
            }
            else if (await AttachAsync(session, item.Path, item.Alias, item.IsReadOnly, inputs))
            {
                attached.Add(item.Alias);
            }
        }

        if (attached.Count != 0)
        {
            shell.Work.Report($"Attached {string.Join(", ", attached)} to {session.Name}.");
        }

        if (missing.Count != 0)
        {
            await AskMissingAsync(session, missing, shell.Interrupts(inputs));
        }
    }

    /// <summary>Reports whether a database can be found again after a restart.</summary>
    /// <param name="session">Database.</param>
    /// <returns>Whether it is an ordinary file.</returns>
    private static bool IsLasting(NativeSession session) => session is { Store.Path: not null, IsCopy: false };

    /// <summary>Reports whether both databases are files that can be found again.</summary>
    /// <param name="session">Database that receives the attachment.</param>
    /// <param name="values">Form values.</param>
    /// <returns>Whether the attachment can be restored.</returns>
    private static bool IsRestorable(NativeSession session, FormValues values) =>
        IsLasting(session) && (values.Choice<NativeSession>(Origin) is not { } other || IsLasting(other));

    /// <summary>Describes the name of an attached database.</summary>
    /// <param name="session">Database that receives the attachment.</param>
    /// <returns>The field.</returns>
    private static FormField AliasField(NativeSession session) => FormField.Text(Alias, "Name in queries") with
    {
        IsRequired = true,
        Help = "Letters, digits and underscores.",
        Validate = values =>
        {
            var alias = values.Text(Alias);
            return NativeAttachments.Problem(alias) ?? (session.Attachments.Items.ContainsKey(alias) ? $"Another database is already attached as '{alias}'." : null);
        },
    };

    /// <summary>Suggests a name from the chosen database.</summary>
    /// <param name="session">Database that receives the attachment.</param>
    /// <param name="values">Form values.</param>
    /// <returns>An unused name, or an empty string before a file is chosen.</returns>
    private static string SuggestAlias(NativeSession session, FormValues values)
    {
        var name = values.Choice<NativeSession>(Origin)?.Name ?? values.Text(Target);
        return name.Length == 0 ? string.Empty : session.Attachments.Suggest(name);
    }

    /// <summary>Finds the name of a lent database.</summary>
    /// <param name="session">Source that borrows it.</param>
    /// <param name="store">Lent database.</param>
    /// <returns>Its name, or null.</returns>
    private static string? AliasOf(NativeSession session, NativeStore store)
    {
        foreach (var item in session.Attachments.Items.Values)
        {
            if (ReferenceEquals(item.Store, store))
            {
                return item.Alias;
            }
        }

        return null;
    }

    /// <summary>Copies the remembered attachments without one of them.</summary>
    /// <param name="saved">Remembered attachments, or null.</param>
    /// <param name="alias">Name to leave out.</param>
    /// <returns>The other attachments.</returns>
    private static List<SavedAttachment> Without(IReadOnlyList<SavedAttachment>? saved, string alias)
    {
        var kept = new List<SavedAttachment>(saved ?? []);
        _ = kept.RemoveAll(item => item.Alias.Equals(alias, StringComparison.OrdinalIgnoreCase));
        return kept;
    }

    /// <summary>Lists the open databases that can be attached to another one.</summary>
    /// <param name="session">Database that receives the attachment.</param>
    /// <returns>Choices, starting with a file.</returns>
    private List<FormChoice> Origins(NativeSession session)
    {
        var choices = new List<FormChoice> { new("A database file") };
        foreach (var source in shell.Sources.Items)
        {
            if (source is NativeSession other && !ReferenceEquals(other, session))
            {
                choices.Add(new(other.Name, other, other.Location));
            }
        }

        return choices;
    }

    /// <summary>Tells which databases were not attached again, and asks whether to try it the next time.</summary>
    /// <param name="session">Source that opened.</param>
    /// <param name="missing">Databases whose files do not exist.</param>
    /// <param name="isLate">Whether the user has continued with something else.</param>
    /// <returns>Completion of the question.</returns>
    private async Task AskMissingAsync(NativeSession session, List<SavedAttachment> missing, bool isLate)
    {
        var lines = string.Join(Environment.NewLine, missing.ConvertAll(static item => $"{item.Alias}: {item.Path}"));
        var (title, reason) = missing.Count == 1
            ? ($"{missing[0].Alias} was not attached", "the file of this database does not exist. It may have been moved, renamed or deleted, or its drive is not connected.")
            : ($"{missing.Count:N0} databases were not attached", "the files of these databases do not exist. They may have been moved, renamed or deleted, or their drive is not connected.");
        var text = $"{session.Name} is open, but {reason}{Environment.NewLine}{lines}";
        if (!await shell.Dialogs.ConfirmAsync(title, text, "Do not attach again", isLate: isLate))
        {
            return;
        }

        foreach (var item in missing)
        {
            memory.Update(session.Location, record => record with { Attachments = Without(record.Attachments, item.Alias) });
        }
    }

    /// <summary>Asks for a database and attaches it.</summary>
    /// <param name="session">Database that receives the attachment.</param>
    /// <returns>Completion after the explorer shows it.</returns>
    private async Task AttachAsync(NativeSession session)
    {
        var origins = Origins(session);
        var form = new FormSpec($"Attach a database to {session.Name}", "Attach", [
            FormField.Choice(Origin, "Database", [.. origins]) with { IsVisible = _ => origins.Count > 1 },
            FormField.OpenFile(Target, "Database file", FileType) with { IsRequired = true, IsVisible = static values => values[Origin] is not NativeSession },
            AliasField(session) with { Suggest = values => SuggestAlias(session, values) },
            FormField.Check(Protects, "Refuse changes to the attached database", true),
            FormField.Check(Restores, $"Attach it again when {session.Name} opens", true) with { IsVisible = values => IsRestorable(session, values) },
        ]) { Text = $"Queries in {session.Name} can then use its tables, for example SELECT * FROM name.main.table." };
        if (await FormDialog.ShowAsync(shell, form) is not { } values)
        {
            return;
        }

        var alias = values.Text(Alias);
        var isReadOnly = values.Flag(Protects);
        var path = (values.Choice<NativeSession>(Origin)?.Store.Path ?? values.Text(Target)) is { Length: > 0 } text ? Path.GetFullPath(text) : string.Empty;
        var attached = values.Choice<NativeSession>(Origin) is { } other
            ? await LendAsync(session, other, alias, isReadOnly)
            : await AttachAsync(session, path, alias, isReadOnly, shell.Inputs);
        if (!attached)
        {
            return;
        }

        if (values.Flag(Restores) && path.Length != 0 && IsRestorable(session, values))
        {
            Remember(session, new(alias, path, isReadOnly));
        }

        shell.Work.Report($"Attached {alias} to {session.Name}. Write {alias}.main.table to use its tables.");
    }

    /// <summary>Attaches a file. A file that is already open is lent by its source.</summary>
    /// <param name="session">Database that receives the attachment.</param>
    /// <param name="path">Full path.</param>
    /// <param name="alias">Name in queries.</param>
    /// <param name="isReadOnly">Whether changes are refused.</param>
    /// <param name="inputs">Number of keys and clicks when the user asked for it.</param>
    /// <returns>Whether the database is attached.</returns>
    private async Task<bool> AttachAsync(NativeSession session, string path, string alias, bool isReadOnly, long inputs)
    {
        if (shell.Sources.Find(path) is NativeSession open)
        {
            return await LendAsync(session, open, alias, isReadOnly);
        }

        if (await opener.ReadAsync(path, inputs) is not { } store)
        {
            return false;
        }

        var (attached, _) = await shell.Work.RunAsync($"Attaching {alias}", async token =>
        {
            await session.Attachments.AdoptAsync(alias, store, isReadOnly, token).ConfigureAwait(false);
            return true;
        });
        await shell.RefreshAsync(session);
        return attached;
    }

    /// <summary>Creates a database and attaches it.</summary>
    /// <param name="session">Database that receives the attachment.</param>
    /// <returns>Completion after the explorer shows it.</returns>
    private async Task AttachNewAsync(NativeSession session)
    {
        var path = string.Empty;
        var alias = string.Empty;
        var form = new FormSpec($"Attach a new database to {session.Name}", "Create and attach", [
            FormField.Check(InMemory, "Keep it only in memory") with { Help = "Its tables are lost when it is detached." },
            FormField.SaveFile(Target, "Database file", FileType) with
            {
                Default = NewFile.InDocuments("attached", SourceFactory.DatabaseExtension),
                IsRequired = true,
                IsVisible = static values => !values.Flag(InMemory),
            },
            AliasField(session) with { Suggest = values => session.Attachments.Suggest(values.Flag(InMemory) ? "scratch" : values.Text(Target)) },
        ])
        {
            Submit = async (values, progress, token) =>
            {
                progress.Report(new("Creating the database"));
                alias = values.Text(Alias);
                if (values.Flag(InMemory))
                {
                    _ = await session.Attachments.AttachAsync(alias, ":memory:", false, token).ConfigureAwait(false);
                    return;
                }

                path = NewFile.Checked(values.Text(Target), SourceFactory.DatabaseExtension);
                var store = await NativeStore.OpenAsync(path, new() { Create = true }, token).ConfigureAwait(false);
                await session.Attachments.AdoptAsync(alias, store, false, token).ConfigureAwait(false);
            },
        };
        if (await FormDialog.ShowAsync(shell, form) is null)
        {
            return;
        }

        if (path.Length != 0 && IsLasting(session))
        {
            Remember(session, new(alias, path, false));
        }

        await shell.RefreshAsync(session);
        shell.Work.Report($"Attached {alias} to {session.Name}. Write {alias}.main.table to use its tables.");
    }

    /// <summary>Attaches the database of another source.</summary>
    /// <param name="session">Database that receives the attachment.</param>
    /// <param name="other">Source that owns the database.</param>
    /// <param name="alias">Name in queries.</param>
    /// <param name="isReadOnly">Whether changes are refused.</param>
    /// <returns>Whether the database is attached.</returns>
    private async Task<bool> LendAsync(NativeSession session, NativeSession other, string alias, bool isReadOnly)
    {
        var (attached, _) = await shell.Work.RunAsync(
            $"Attaching {other.Name}",
            async token => await session.Attachments.AttachAsync(alias, other.Store, isReadOnly, token).ConfigureAwait(false));
        await shell.RefreshAsync(session);
        return attached;
    }

    /// <summary>Detaches a database after its pages were closed.</summary>
    /// <param name="target">Attached database, or its source.</param>
    /// <returns>Completion after the explorer no longer shows it.</returns>
    private async Task DetachAsync(CommandTarget target)
    {
        var session = (NativeSession)target.Source;
        if (await ChooseAsync(target, session) is not { } alias || !session.Attachments.Items.TryGetValue(alias, out var attachment))
        {
            return;
        }

        var isLost = attachment is { IsOwned: true, Store.Path: null };
        if (isLost && !await shell.Dialogs.ConfirmAsync($"Discard {alias}?", $"{alias} exists only in memory. Its tables are lost when it is detached.", $"Discard {alias}", true))
        {
            return;
        }

        if (!await DetachAsync(session, alias))
        {
            return;
        }

        memory.Update(session.Location, record => record with { Attachments = Without(record.Attachments, alias) });
        shell.Work.Report($"Detached {alias} from {session.Name}.");
    }

    /// <summary>Closes the pages of an attached database and detaches it.</summary>
    /// <param name="session">Source.</param>
    /// <param name="alias">Name in queries.</param>
    /// <returns>Whether it is detached.</returns>
    private async Task<bool> DetachAsync(NativeSession session, string alias)
    {
        if (!await ClosePagesAsync(session, alias))
        {
            return false;
        }

        await combined.ReleaseAsync(session.Attachments.Store(alias));
        var (detached, _) = await shell.Work.RunAsync($"Detaching {alias}", async token =>
        {
            await session.Attachments.DetachAsync(alias, token).ConfigureAwait(false);
            return true;
        });
        await shell.RefreshAsync(session);
        return detached;
    }

    /// <summary>Closes the pages of an attached database after asking about unsaved work.</summary>
    /// <param name="session">Source.</param>
    /// <param name="alias">Name in queries.</param>
    /// <returns>Whether all of them are closed.</returns>
    private Task<bool> ClosePagesAsync(NativeSession session, string alias)
    {
        var pages = new List<IPage>();
        foreach (var page in shell.Pages.Items)
        {
            if (ReferenceEquals(page.Session, session) && alias.Equals(page.Item?.Database, StringComparison.OrdinalIgnoreCase))
            {
                pages.Add(page);
            }
        }

        return shell.Pages.CloseAsync(pages);
    }

    /// <summary>Finds the attached database of a command, asking when it is not clear.</summary>
    /// <param name="target">Target of the command.</param>
    /// <param name="session">Source.</param>
    /// <returns>Its name, or null when the user canceled.</returns>
    private async Task<string?> ChooseAsync(CommandTarget target, NativeSession session)
    {
        if (target.Item is { Kind: CatalogKind.Database, Name: var name })
        {
            return name;
        }

        var entries = new List<PaletteEntry>(session.Attachments.Items.Count);
        foreach (var item in session.Attachments.Items.Values)
        {
            entries.Add(new(item.Alias, item.Location, Icons.Server, static () => Task.CompletedTask));
        }

        return (await CommandPalette.ChooseAsync(shell, "Detach a database", entries))?.Title;
    }

    /// <summary>Detaches a closing database from every source that uses it.</summary>
    /// <param name="closing">Source that closes.</param>
    /// <returns>Completion after nobody uses it.</returns>
    private async Task ReleaseAsync(IDataSession closing)
    {
        foreach (var (session, alias) in Users(closing))
        {
            _ = await DetachAsync(session, alias);
        }
    }

    /// <summary>Closes the pages that show a closing database as a part of other sources.</summary>
    /// <param name="closing">Source that is about to close.</param>
    /// <returns>Whether it can close, which is not the case when the user keeps unsaved work.</returns>
    private async Task<bool> CanReleaseAsync(IDataSession closing)
    {
        foreach (var (session, alias) in Users(closing))
        {
            if (!await ClosePagesAsync(session, alias))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Finds the sources to which a database is attached.</summary>
    /// <param name="attached">Open source.</param>
    /// <returns>The sources with the names that they use.</returns>
    private List<(NativeSession Session, string Alias)> Users(IDataSession attached)
    {
        var users = new List<(NativeSession Session, string Alias)>();
        if (attached is not NativeSession { Store: var store })
        {
            return users;
        }

        foreach (var source in shell.Sources.Items)
        {
            if (source is NativeSession session && !ReferenceEquals(session, attached) && AliasOf(session, store) is { } alias)
            {
                users.Add((session, alias));
            }
        }

        return users;
    }

    /// <summary>Remembers an attachment.</summary>
    /// <param name="session">Database that receives the attachment.</param>
    /// <param name="attachment">Attachment.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    private void Remember(NativeSession session, SavedAttachment attachment) =>
        memory.Update(session.Location, record => record with { Attachments = [.. Without(record.Attachments, attachment.Alias), attachment] });

    /// <summary>Reports whether an attached database is attached again automatically.</summary>
    /// <param name="target">Attached database.</param>
    /// <returns>Whether it is remembered.</returns>
    private bool IsKept(CommandTarget target)
    {
        foreach (var item in memory.Find(target.Session?.Location ?? string.Empty).Attachments ?? [])
        {
            if (item.Alias.Equals(target.Item?.Name, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Starts or stops attaching a database automatically.</summary>
    /// <param name="target">Attached database.</param>
    private void Keep(CommandTarget target)
    {
        var session = (NativeSession)target.Source;
        var attachment = session.Attachments.Items[target.Item!.Name];
        if (IsKept(target))
        {
            memory.Update(session.Location, record => record with { Attachments = Without(record.Attachments, attachment.Alias) });
            shell.Work.Report($"{attachment.Alias} is not attached automatically any more.");
            return;
        }

        Remember(session, new(attachment.Alias, attachment.Store.Path!, attachment.IsReadOnly));
        shell.Work.Report($"{attachment.Alias} is attached again when {session.Name} opens.");
    }

    /// <summary>Chooses another source and starts to copy its tables.</summary>
    /// <param name="target">Source that receives the tables.</param>
    /// <returns>Completion of the copy dialog.</returns>
    private async Task CopyFromAsync(CommandTarget target)
    {
        if (shell.Commands.Find(CopyCommand) is not { } command)
        {
            return;
        }

        var others = new List<IDataSession>(shell.Sources.Items.Count);
        foreach (var source in shell.Sources.Items)
        {
            if (!ReferenceEquals(source, target.Session) && command.Accepts(source))
            {
                others.Add(source);
            }
        }

        if (await SourcePicker.ChooseAsync(shell, "Copy tables", others) is { } chosen)
        {
            await CopyTablesDialog.RunAsync(new(shell, chosen, null, target.Page), target.Session);
        }
    }
}
