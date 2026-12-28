// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Links;
using ReactiveDB.UI.Features.Links;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.Tests.Views;
using ReactiveDB.UI.Views;
using ReactiveDB.UI.Views.Links;

namespace ReactiveDB.UI.Tests.Features.Links;

/// <summary>Uses the sharing of databases like a person: with commands, keys and the texts on the screen.</summary>
/// <param name="view">Window content.</param>
internal sealed class LinkWindow(MainView view)
{
    /// <summary>Name of the shared operation.</summary>
    internal const string Operation = "items.list";

    /// <summary>Name of the invited person.</summary>
    internal const string Person = "Ada";

    /// <summary>Gets the parts of the application.</summary>
    internal AppShell Shell => view.Shell;

    /// <summary>Gets the shown list of the section.</summary>
    internal LinkTable Table => ((ShareView)((SectionPage)Shell.Pages.Current!).Current!.View).Current;

    /// <summary>Waits for a button.</summary>
    /// <param name="name">Text or accessible name.</param>
    /// <param name="root">Search root.</param>
    /// <returns>Completion when it is shown.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static Task UntilShownAsync(string name, Visual root) => Interface.UntilAsync(() =>
    {
        foreach (var visual in root.GetVisualDescendants())
        {
            if (visual is Button { IsEffectivelyVisible: true } button && Interface.NameOf(button) == name)
            {
                return true;
            }
        }

        return false;
    });

    /// <summary>Adds an in-memory database with one table.</summary>
    /// <returns>The database.</returns>
    internal async Task<IDataSession> AddShopAsync()
    {
        var shop = SourceFactory.CreateMemory(1);
        _ = await shop.ExecuteAsync("CREATE TABLE items (id INTEGER, name VARCHAR); INSERT INTO items VALUES (1, 'Pen'), (2, 'Ink'), (3, 'Cap');", CancellationToken.None);
        await Shell.Sources.AddAsync(shop, null);
        return shop;
    }

    /// <summary>Shares every table of a database with the usual settings.</summary>
    /// <param name="database">Database.</param>
    /// <returns>Completion when clients can connect.</returns>
    internal async Task ShareAsync(IDataSession database)
    {
        var shared = Shell.Commands.RunAsync("share", new(Shell, database));
        await UntilShownAsync("Share");
        Interface.Click(Shell.Dialogs, "All");

        // Another test program can take the suggested port before the click. The dialog would then stay open.
        Enter("Port", $"{LinkAddresses.FreePort(0)}");
        await Interface.SubmitAsync(Shell.Dialogs, shared, "Share");

        // The section grows when its state arrives, which would move a button away from a click.
        await UntilTextAsync("Invite a person or program under Clients.");
    }

    /// <summary>Creates an invitation with the keyboard.</summary>
    /// <param name="path">Invitation file.</param>
    /// <returns>The password.</returns>
    internal async Task<string> InviteAsync(string path)
    {
        Go(ShareView.ClientsTab);
        Interface.Click(view, "Invite someone…");
        await UntilShownAsync("Create invitation");
        Enter("Name of the person or program", Person);
        Enter("Save as", path);
        var password = Box("Password of the file").Text!;
        await Interface.SubmitAsync(Shell.Dialogs);
        await UntilShownAsync("Copy password");
        Interface.Press(view, PhysicalKey.Escape);
        await Interface.UntilAsync(() => !Shell.Dialogs.IsOpen);
        return password;
    }

    /// <summary>Connects to a shared database with an invitation.</summary>
    /// <param name="path">Invitation file.</param>
    /// <param name="password">Its password.</param>
    /// <returns>The remote database.</returns>
    internal async Task<LinkSession> ConnectAsync(string path, string password)
    {
        var connecting = Shell.Commands.RunAsync("connect-shared");
        await UntilShownAsync("Connect");
        Enter("Invitation file", path);
        Enter("Password of the file", password);
        await Interface.SubmitAsync(Shell.Dialogs, connecting);
        return (LinkSession)Shell.Sources.Items[^1];
    }

    /// <summary>Runs an operation of a remote database.</summary>
    /// <param name="session">Remote database.</param>
    /// <param name="name">Operation.</param>
    /// <returns>Completion of the command.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Task RunAsync(LinkSession session, string name) => Shell.Commands.RunAsync("run-operation", new(Shell, session, session.Find(name)!.Item));

    /// <summary>Shows a list of the section.</summary>
    /// <param name="tab">Position.</param>
    internal void Go(int tab)
    {
        ((ShareView)((SectionPage)Shell.Pages.Current!).Current!.View).Go(tab);
        Interface.Find<LinkTable>(view, static table => table.IsVisible).FocusRows();
    }

    /// <summary>Waits until the status of the current operation contains a text.</summary>
    /// <param name="text">Text.</param>
    /// <returns>Completion when it is shown.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Task UntilStatusAsync(string text) => Interface.UntilAsync(() => Shell.Pages.Current is OperationPage page && page.Status.Contains(text, StringComparison.Ordinal));

    /// <summary>Waits until a text is visible.</summary>
    /// <param name="text">Part of the text.</param>
    /// <returns>Completion when it is shown.</returns>
    /// <exception cref="InvalidOperationException">Only other texts are visible.</exception>
    internal async Task UntilTextAsync(string text)
    {
        try
        {
            await Interface.UntilAsync(() => Texts().Exists(shown => shown.Contains(text, StringComparison.Ordinal)));
        }
        catch (OperationCanceledException error)
        {
            throw new InvalidOperationException($"'{text}' was not shown, only: {string.Join(" | ", Texts())}", error);
        }
    }

    /// <summary>Waits for a button of a dialog.</summary>
    /// <param name="name">Text or accessible name.</param>
    /// <returns>Completion when it is shown.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal Task UntilShownAsync(string name) => UntilShownAsync(name, Shell.Dialogs);

    /// <summary>Replaces the text of a field with keys.</summary>
    /// <param name="label">Label.</param>
    /// <param name="text">Text.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal void Enter(string label, string text) => Interface.Enter(Box(label), text);

    /// <summary>Finds a field of the dialog.</summary>
    /// <param name="label">Label.</param>
    /// <returns>The field.</returns>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal TextBox Box(string label) => Interface.Find<TextBox>(Shell.Dialogs, box => AutomationProperties.GetName(box) == label && box.IsEffectivelyVisible);

    /// <summary>Lists the visible texts.</summary>
    /// <returns>The texts in the order of the visual tree.</returns>
    private List<string> Texts()
    {
        var texts = new List<string>();
        foreach (var visual in view.GetVisualDescendants())
        {
            if (visual is TextBlock { IsEffectivelyVisible: true, Text: { Length: > 0 } shown })
            {
                texts.Add(shown);
            }
        }

        return texts;
    }
}
