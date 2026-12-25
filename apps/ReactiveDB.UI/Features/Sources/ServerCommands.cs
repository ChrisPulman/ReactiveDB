// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Input;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Platform;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Sources;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Sources;
using ReactiveUI.Primitives;

namespace ReactiveDB.UI.Features.Sources;

/// <summary>Connects to servers and looks after saved connections.</summary>
/// <param name="shell">Application.</param>
/// <param name="memory">Saved connections.</param>
/// <param name="vault">Password facility of the operating system, or null.</param>
internal sealed class ServerCommands(AppShell shell, SourceMemory memory, IPasswordVault? vault)
{
    /// <summary>Position after the commands that open files.</summary>
    private const int OpenOrder = 2;

    /// <summary>Position of the commands for an open connection.</summary>
    private const int SourceOrder = 6;

    /// <summary>Verb that connects.</summary>
    private const string Connect = "Connect";

    /// <summary>Saves and removes connections.</summary>
    private readonly ConnectionKeeper _keeper = new(shell, memory, vault);

    /// <summary>Settings of the open connections, which only stay in memory.</summary>
    private readonly Dictionary<IDataSession, ServerAddress> _addresses = [];

    /// <summary>Registers the commands.</summary>
    internal void Register()
    {
        _ = shell.Sources.Removed.Subscribe(session => _ = _addresses.Remove(session));
        shell.Commands.AddEntries(CommandPlaces.OpenMenu, Entries);
        shell.Commands.Register(
            new AppCommand(CommandIds.Connect, "Connect to a server…", CommandGroup.Sources, _ => ConnectAsync(new ConnectStart()))
            {
                Order = 1,
                Tip = "Connect to PostgreSQL, MySQL, MariaDB, SQL Server, a SQLite file or a ReactiveDB database link",
                Gesture = new(Key.O, KeyModifiers.Control | KeyModifiers.Shift),
                Places = CommandPlaces.OpenMenu,
            },
            new AppCommand("saved-connections", "Saved connections…", CommandGroup.Sources, _ => ManageAsync())
            {
                Order = OpenOrder,
                Tip = "Connect to, change, duplicate or remove a saved connection",
                Applies = _ => memory.Connections.Count != 0,
                Requirement = "Save a connection first. The form of 'Connect to a server…' has an option for it.",
                Places = CommandPlaces.OpenMenu,
            },
            new AppCommand("reconnect", "Reconnect", CommandGroup.Sources, target => ReconnectAsync((ProviderSession)target.Source))
            {
                Order = SourceOrder,
                Tip = "Connect again after the server was restarted or the network failed",
                NeedsSource = true,
                Accepts = _addresses.ContainsKey,
                Places = CommandPlaces.SourceMenu,
            },
            new AppCommand("change-connection", "Connect with other settings…", CommandGroup.Sources, target => ConnectAsync(StartOf(target.Source)))
            {
                Order = SourceOrder,
                Tip = "Open the form with the settings of this connection",
                NeedsSource = true,
                Accepts = _addresses.ContainsKey,
                Places = CommandPlaces.SourceMenu,
            },
            new AppCommand("open-server-database", "Open another database of this server…", CommandGroup.Sources, target => OpenDatabaseAsync((ProviderSession)target.Source))
            {
                Order = SourceOrder,
                Tip = "Choose a database of the same server and open it as a source of its own",
                NeedsSource = true,
                Accepts = _addresses.ContainsKey,
                Places = CommandPlaces.SourceMenu,
            },
            new AppCommand("save-connection", "Save this connection…", CommandGroup.Sources, target => EditAsync(StartOf(target.Source), null))
            {
                Order = SourceOrder,
                Tip = "Keep the settings under a name to connect again later",
                NeedsSource = true,
                Accepts = _addresses.ContainsKey,
                Places = CommandPlaces.SourceMenu,
            });
    }

    /// <summary>Asks for the missing details of a recent server.</summary>
    /// <param name="recent">Recent server.</param>
    /// <returns>Completion of the dialog.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Task ConnectAsync(RecentSource recent) => ConnectAsync(new ConnectStart { Address = ServerAddress.From(recent) });

    /// <summary>Connects to a server while the user waits for it.</summary>
    /// <param name="address">Server.</param>
    /// <param name="cancellationToken">Whether the user has given up.</param>
    /// <returns>The connection.</returns>
    private static async Task<IDataSession> OpenAsync(ServerAddress address, CancellationToken cancellationToken)
    {
        var session = await SourceFactory.OpenServerAsync(address.Dialect, address.Details, cancellationToken).ConfigureAwait(false);
        return await SourceList.AcceptAsync(session, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Asks for details and connects.</summary>
    /// <param name="start">First values.</param>
    /// <returns>Completion of the dialog.</returns>
    private async Task ConnectAsync(ConnectStart start)
    {
        using var form = new ConnectForm(shell, vault, start);
        ServerAddress? address = null;
        RecentSource? recent = null;
        IDataSession? session = null;
        FormValues? answer = null;
        var connected = await form.ShowAsync("Connect to a server", Connect, async (values, token) =>
        {
            answer = values;
            if (values.Flag(ConnectFields.Saves))
            {
                CheckName(values, start.Name);
            }

            address = await ConnectFields.ReadServerAsync(values, start, vault, token).ConfigureAwait(false);
            if (address is null)
            {
                (var file, recent) = await ConnectFields.OpenAsync(values, token).ConfigureAwait(false);
                session = await SourceList.AcceptAsync(file, token).ConfigureAwait(false);
                return;
            }

            session = await OpenAsync(address, token).ConfigureAwait(false);
        });
        if (session is null)
        {
            return;
        }

        if (!connected)
        {
            // A dialog closed while it was connecting must not leave a connection behind.
            await session.DisposeAsync();
            return;
        }

        if (ConnectFields.CreatesFile(answer!))
        {
            shell.Settings.Update(current => current.WithoutEditors(session.Location));
        }

        await AddAsync(session, address, recent);
        if (address is not null && answer!.Flag(ConnectFields.Saves))
        {
            await _keeper.SaveAsync(answer, address, start.Name.Length == 0 ? null : start.Name);
        }
    }

    /// <summary>Connects to a saved server, asking only for what is missing.</summary>
    /// <param name="saved">Saved connection.</param>
    /// <returns>Completion after the source is shown or the user canceled.</returns>
    private async Task ConnectAsync(SavedConnection saved)
    {
        var start = StartOf(saved);
        if (!saved.KeepsPassword || vault is null || start.Address is not { } known)
        {
            await ConnectAsync(start);
            return;
        }

        ServerAddress? address = null;
        var inputs = shell.Inputs;
        var (succeeded, session) = await shell.Work.RunAsync($"Connecting to {saved.Name}", async token =>
        {
            var password = await vault.ReadAsync(saved.Name, token).ConfigureAwait(false);
            address = known with { Details = known.Details with { Password = password ?? string.Empty } };
            return await OpenAsync(address, token).ConfigureAwait(false);
        });
        if (succeeded)
        {
            await AddAsync(session!, address, null, inputs);
        }
        else if (shell.Work.Latest.Value is { IsError: true, Text: var failure })
        {
            await ConnectAsync(start with { Failure = failure, IsLate = shell.Interrupts(inputs) });
        }
    }

    /// <summary>Requires a name that no other saved connection has.</summary>
    /// <param name="values">Answers.</param>
    /// <param name="previous">Name of the saved connection that is replaced, or null.</param>
    /// <exception cref="InputException">The name is taken.</exception>
    private void CheckName(FormValues values, string? previous)
    {
        var name = values.Text(ConnectFields.Name);
        if (!name.Equals(previous, StringComparison.OrdinalIgnoreCase) && memory.FindConnection(name) is not null)
        {
            throw new InputException($"Another connection is saved as {name}. Choose another name.");
        }
    }

    /// <summary>Shows a new connection.</summary>
    /// <param name="session">Connection.</param>
    /// <param name="address">Server, or null for a file or link.</param>
    /// <param name="recent">Entry for the recent list, or null to create it from the server.</param>
    /// <param name="inputs">Number of keys and clicks before the connection was opened in the background, or null.</param>
    /// <returns>Completion after the source is shown.</returns>
    private Task AddAsync(IDataSession session, ServerAddress? address, RecentSource? recent, long? inputs = null)
    {
        if (address is not null)
        {
            _addresses[session] = address;
        }

        return shell.Sources.AddAsync(session, recent ?? address?.ToRecent(), inputs);
    }

    /// <summary>Lists the saved connections for the Open menu and the palette.</summary>
    /// <returns>Saved connections.</returns>
    private List<PaletteEntry> Entries()
    {
        var entries = new List<PaletteEntry>(memory.Connections.Count);
        foreach (var saved in memory.Connections)
        {
            entries.Add(new($"Connect to {saved.Name}", $"{saved.Adapter}, {saved.Location}", Icons.Server, () => ConnectAsync(saved)));
        }

        return entries;
    }

    /// <summary>Shows the saved connections and what can be done with them.</summary>
    /// <returns>Completion of the dialogs.</returns>
    private async Task ManageAsync()
    {
        memory.Refresh();
        var place = 0;
        while (memory.Connections.Count != 0)
        {
            var choices = new List<ChoiceItem>(memory.Connections.Count);
            foreach (var saved in memory.Connections)
            {
                choices.Add(new(saved.Name, $"{saved.Adapter}, {saved.Location}{(saved.KeepsPassword ? ", with password" : string.Empty)}", saved));
            }

            var list = ChoiceList.Create("Choose a connection.", "Saved connections", choices, Math.Min(place, choices.Count - 1));
            var step = SavedStep.Connect;
            var options = new DialogOptions { Start = list.FocusSelected, Extra = [Button("Edit…", SavedStep.Edit), Button("Duplicate…", SavedStep.Duplicate), Button("Remove", SavedStep.Remove)] };
            var connects = await shell.Dialogs.ShowAsync("Saved connections", list, Connect, static (_, _) => Task.CompletedTask, options);
            if (list.Selected?.Value is not SavedConnection chosen || (!connects && step is SavedStep.Connect))
            {
                return;
            }

            if (step is SavedStep.Connect)
            {
                await ConnectAsync(chosen);
                return;
            }

            place = PlaceOf(chosen.Name);
            if (await RunAsync(chosen, step) is { } name)
            {
                place = PlaceOf(name);
            }

            Avalonia.Controls.Button Button(string text, SavedStep next) => Build.Action(text, $"{text.TrimEnd('…')} the selected connection", () =>
            {
                step = next;
                shell.Dialogs.Dismiss();
            });
        }
    }

    /// <summary>Changes a saved connection.</summary>
    /// <param name="saved">Saved connection.</param>
    /// <param name="step">What to do.</param>
    /// <returns>Name of the connection to select afterwards, or null when it was removed.</returns>
    private async Task<string?> RunAsync(SavedConnection saved, SavedStep step)
    {
        if (step is SavedStep.Edit)
        {
            return await EditAsync(StartOf(saved), saved.Name) ?? saved.Name;
        }

        if (step is SavedStep.Duplicate)
        {
            var name = $"{saved.Name} copy";
            for (var number = 2; memory.FindConnection(name) is not null; number++)
            {
                name = $"{saved.Name} copy {number}";
            }

            // The password belongs to the original connection.
            return await EditAsync(StartOf(saved) with { Name = name, KeepsPassword = false }, null) ?? saved.Name;
        }

        var text = $"The settings of {saved.Name} are removed from this computer. The server and its data stay.";
        if (!await shell.Dialogs.ConfirmAsync($"Remove {saved.Name}?", text, $"Remove {saved.Name}", true))
        {
            return saved.Name;
        }

        await _keeper.RemoveAsync(saved);
        return null;
    }

    /// <summary>Changes the settings of a saved connection, or saves new ones.</summary>
    /// <param name="start">First values.</param>
    /// <param name="previous">Name of the saved connection, or null for a new one.</param>
    /// <returns>Its name, or null when the user canceled.</returns>
    private async Task<string?> EditAsync(ConnectStart start, string? previous)
    {
        var first = start with { OnlySaves = true };
        using var form = new ConnectForm(shell, vault, first);
        ServerAddress? address = null;
        FormValues? answer = null;
        var saved = await form.ShowAsync(previous is null ? "Save a connection" : $"Edit {previous}", "Save", async (values, token) =>
        {
            CheckName(values, previous);
            answer = values;
            address = await ConnectFields.ReadServerAsync(values, first, vault, token).ConfigureAwait(false);
        });
        if (saved)
        {
            await _keeper.SaveAsync(answer!, address!, previous);
            return answer!.Text(ConnectFields.Name);
        }

        return null;
    }

    /// <summary>Finds a saved connection.</summary>
    /// <param name="name">Name.</param>
    /// <returns>Its place in the list, or 0 when it does not exist any more.</returns>
    private int PlaceOf(string name)
    {
        for (var index = 0; index < memory.Connections.Count; index++)
        {
            if (memory.Connections[index].Name.Equals(name, StringComparison.OrdinalIgnoreCase))
            {
                return index;
            }
        }

        return 0;
    }

    /// <summary>Creates the first values of the form from an open connection.</summary>
    /// <param name="session">Open connection.</param>
    /// <returns>First values.</returns>
    private ConnectStart StartOf(IDataSession session) => new() { Address = _addresses[session] };

    /// <summary>Creates the first values of the form from a saved connection.</summary>
    /// <param name="saved">Saved connection.</param>
    /// <returns>First values.</returns>
    private ConnectStart StartOf(SavedConnection saved) => new() { Address = ServerAddress.From(saved, string.Empty), Name = saved.Name, KeepsPassword = saved.KeepsPassword && vault is not null };

    /// <summary>Replaces the connections of a source and reads its tables again.</summary>
    /// <param name="session">Open connection.</param>
    /// <returns>Completion after the explorer shows the tables.</returns>
    private async Task ReconnectAsync(ProviderSession session)
    {
        var (succeeded, _) = await shell.Work.RunAsync($"Connecting to {session.Name} again", async token =>
        {
            await session.ReconnectAsync(token).ConfigureAwait(false);
            return true;
        });
        if (!succeeded)
        {
            return;
        }

        await shell.RefreshAsync(session);
        shell.Work.Report($"Connected to {session.Name} again.");
    }

    /// <summary>Lets the user open another database of the same server.</summary>
    /// <param name="session">Open connection.</param>
    /// <returns>Completion after the database is shown.</returns>
    private async Task OpenDatabaseAsync(ProviderSession session)
    {
        var (listed, names) = await shell.Work.RunAsync($"Reading the databases of {session.Location}", async token => await session.DatabasesAsync(token).ConfigureAwait(false));
        if (!listed)
        {
            return;
        }

        var entries = new List<PaletteEntry>(names!.Count);
        foreach (var name in names)
        {
            entries.Add(new(name, session.Provider.Name, Icons.Database, static () => Task.CompletedTask));
        }

        if (await CommandPalette.ChooseAsync(shell, "Choose a database", entries) is not { Title: var chosen })
        {
            return;
        }

        var address = _addresses[session];
        address = address with { Details = address.Details with { Database = chosen, Label = string.Empty } };
        if (shell.Sources.Find(address.Details.Location) is { } open)
        {
            shell.Explorer.Select(open, null);
            shell.Work.Report($"{open.Name} is already open.");
            return;
        }

        var inputs = shell.Inputs;
        var (opened, database) = await shell.Work.RunAsync($"Opening {chosen}", token => OpenAsync(address, token));
        if (opened)
        {
            await AddAsync(database!, address, null, inputs);
        }
    }
}
