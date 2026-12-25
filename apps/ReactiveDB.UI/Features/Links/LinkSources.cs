// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Links;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Links;

namespace ReactiveDB.UI.Features.Links;

/// <summary>Opens, remembers and forgets databases that somebody else shares.</summary>
internal static class LinkSources
{
    /// <summary>Name of the adapter in the list of recent sources.</summary>
    internal const string Adapter = LinkSession.AdapterName;

    /// <summary>Asks for an invitation and adds the connected database.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="center">Saved connections.</param>
    /// <param name="path">Invitation to open, or an empty string.</param>
    /// <returns>Completion of the dialog.</returns>
    internal static async Task ConnectAsync(AppShell shell, LinkCenter center, string path = "")
    {
        if (await LinkDialog.ShowAsync(shell.Dialogs, shell.Files, center, path) is { } opening)
        {
            await AddAsync(shell, opening);
        }
    }

    /// <summary>Opens a remembered connection, or asks for the invitation when it is not known any more.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="center">Saved connections.</param>
    /// <param name="recent">Recent source.</param>
    /// <returns>Completion of the connection.</returns>
    internal static async Task OpenAsync(AppShell shell, LinkCenter center, RecentSource recent)
    {
        var location = $"{recent.Location}:{recent.Port}";
        if (Find(shell, location, recent.Database) is { } open)
        {
            shell.Explorer.Select(open, null);
            return;
        }

        if (await Task.Run(() => center.Saved(location, recent.Database)) is not { } invitation)
        {
            await ConnectAsync(shell, center);
            return;
        }

        var inputs = shell.Inputs;
        var (succeeded, session) = await shell.Work.RunAsync($"Connecting to {invitation.Name}", async token =>
        {
            var opened = await LinkSession.OpenAsync(invitation.Target, invitation.Identity(), token).ConfigureAwait(false);
            return await SourceList.AcceptAsync(opened, token).ConfigureAwait(false);
        });
        if (succeeded)
        {
            await AddAsync(shell, new(session!, invitation, true), inputs);
        }
    }

    /// <summary>Deletes a remembered connection with its private key.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="center">Saved connections.</param>
    /// <returns>Completion of the dialog.</returns>
    internal static async Task ForgetAsync(AppShell shell, LinkCenter center)
    {
        const string field = "connection";
        var saved = await Task.Run(center.Saved);
        if (saved.Count == 0)
        {
            await shell.Dialogs.MessageAsync("No connection is remembered", "Connections to shared databases are remembered only when you select that in the form.");
            return;
        }

        var choices = new FormChoice[saved.Count];
        for (var index = 0; index < choices.Length; index++)
        {
            choices[index] = new($"{saved[index].Name}, {saved[index].Target.Location}, as {saved[index].Client}", saved[index]);
        }

        var form = new FormSpec("Forget a remembered connection", "Forget", [FormField.Choice(field, "Connection", choices)])
        {
            Text = "The certificate and its private key are deleted from this computer. You need the invitation file and its password to connect again.",
            IsDanger = true,
        };
        if (await FormDialog.ShowAsync(shell, form) is not { } submitted || submitted.Choice<LinkInvitation>(field) is not { } invitation)
        {
            return;
        }

        await Task.Run(() => center.Forget(invitation.Target.Location, invitation.Name));
        shell.Settings.Update(current => current.WithoutRecent(Recent(invitation)));
        shell.Work.Report($"The connection to {invitation.Name} was forgotten.");
    }

    /// <summary>Shows a connected database, or the one that is open already. A new invitation replaces the open one, whose access may have ended.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="opening">Connected database.</param>
    /// <param name="inputs">Number of keys and clicks before the connection was opened in the background, or null.</param>
    /// <returns>Completion of the first catalog read.</returns>
    private static async Task AddAsync(AppShell shell, LinkOpening opening, long? inputs = null)
    {
        var (session, invitation, isRemembered) = opening;
        if (Find(shell, session.Location, session.Name) is { } open && (open.Fingerprint == session.Fingerprint || !await shell.Sources.CloseAsync(open)))
        {
            await session.DisposeAsync();
            shell.Explorer.Select(open, null);
            shell.Work.Report($"{open.Name} is already open.");
            return;
        }

        await shell.Sources.AddAsync(session, isRemembered ? Recent(invitation) : null, inputs);
        var now = TimeProvider.System.GetLocalNow();
        if (CertificateFacts.NeedsAttention(invitation.Expires, now))
        {
            shell.Work.Report($"Your access to {session.Name}: {CertificateFacts.Validity(invitation.Expires, now)}. Ask the owner for a new invitation.");
        }
    }

    /// <summary>Finds a shared database that is open.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="location">First address with its port.</param>
    /// <param name="name">Database name.</param>
    /// <returns>The source, or null.</returns>
    private static LinkSession? Find(AppShell shell, string location, string name) => shell.Sources.Find(location) is LinkSession open && open.Name == name ? open : null;

    /// <summary>Describes a connection for the list of recent sources.</summary>
    /// <param name="invitation">Invitation.</param>
    /// <returns>The entry, without secrets.</returns>
    private static RecentSource Recent(LinkInvitation invitation) => new(Adapter, invitation.Hosts[0], invitation.Port, invitation.Name, invitation.Client);
}
