// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Platform;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State.Sources;

namespace ReactiveDB.UI.Features.Sources;

/// <summary>Saves connections in the settings, and their passwords only in the operating system.</summary>
/// <param name="shell">Application.</param>
/// <param name="memory">Saved connections.</param>
/// <param name="vault">Password facility of the operating system, or null.</param>
internal sealed class ConnectionKeeper(AppShell shell, SourceMemory memory, IPasswordVault? vault)
{
    /// <summary>Saves a connection, and its password when the user asked for that.</summary>
    /// <param name="values">Form values.</param>
    /// <param name="address">Server with its password.</param>
    /// <param name="previous">Name that it replaces, or null for a new connection.</param>
    /// <returns>Completion after everything is stored.</returns>
    internal async Task SaveAsync(FormValues values, ServerAddress address, string? previous)
    {
        var name = values.Text(ConnectFields.Name);
        var password = values.Flag(ConnectFields.Keeps) ? address.Details.Password : string.Empty;
        if (memory.FindConnection(previous ?? name) is { KeepsPassword: true, Name: var old } && (password.Length == 0 || old != name))
        {
            await ForgetAsync(old);
        }

        var isStored = password.Length != 0 && await StoreAsync(name, password);
        memory.SaveConnection(address.ToSaved(name, isStored), previous);
        if (isStored)
        {
            shell.Work.Report($"Saved {name}. {vault!.Name} keeps the password.");
        }
        else if (password.Length == 0)
        {
            shell.Work.Report($"Saved {name} without a password.");
        }
        else
        {
            shell.Work.Report(new InvalidOperationException($"{name} is saved without its password, because {vault?.Name} did not accept it."));
        }
    }

    /// <summary>Removes a saved connection and its password.</summary>
    /// <param name="saved">Saved connection.</param>
    /// <returns>Completion after both are removed.</returns>
    internal async Task RemoveAsync(SavedConnection saved)
    {
        memory.RemoveConnection(saved.Name);
        if (saved.KeepsPassword)
        {
            await ForgetAsync(saved.Name);
        }
    }

    /// <summary>Stores a password in the operating system.</summary>
    /// <param name="name">Name of the connection.</param>
    /// <param name="password">Password.</param>
    /// <returns>Whether the operating system accepted it.</returns>
    private async Task<bool> StoreAsync(string name, string password)
    {
        if (vault is null)
        {
            return false;
        }

        var (_, isStored) = await shell.Work.RunAsync("Storing the password", token => vault.SaveAsync(name, password, token));
        return isStored;
    }

    /// <summary>Removes a password from the operating system.</summary>
    /// <param name="name">Name of the connection.</param>
    /// <returns>Completion after the removal.</returns>
    private async Task ForgetAsync(string name)
    {
        if (vault is null)
        {
            return;
        }

        _ = await shell.Work.RunAsync("Removing the stored password", async token =>
        {
            await vault.RemoveAsync(name, token).ConfigureAwait(false);
            return true;
        });
    }
}
