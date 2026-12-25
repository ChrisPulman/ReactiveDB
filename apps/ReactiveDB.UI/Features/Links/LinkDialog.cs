// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using Avalonia.Automation;
using Avalonia.Controls;
using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Links;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;
using ReactiveDB.UI.State.Links;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Features.Links;

/// <summary>Asks how to reach a shared database, checks the connection on request, and connects.</summary>
internal sealed class LinkDialog : IDisposable
{
    /// <summary>Title of the dialog.</summary>
    private const string Title = "Connect to a shared database";

    /// <summary>Verb on the button.</summary>
    private const string Verb = "Connect";

    /// <summary>Entered values.</summary>
    private readonly FormView _form;

    /// <summary>Saved connections.</summary>
    private readonly LinkCenter _center;

    /// <summary>Result of the check.</summary>
    private readonly TextBlock _outcome = Build.Text(string.Empty, Palette.Muted);

    /// <summary>Starts the check.</summary>
    private readonly Button _test;

    /// <summary>Stops the check when the dialog closes.</summary>
    private readonly CancellationTokenSource _closing = new();

    /// <summary>Connected database, or null.</summary>
    private LinkOpening? _opening;

    /// <summary>Initializes a new instance of the <see cref="LinkDialog"/> class.</summary>
    /// <param name="files">File dialogs.</param>
    /// <param name="center">Saved connections.</param>
    /// <param name="path">Invitation, or an empty string.</param>
    private LinkDialog(Files files, LinkCenter center, string path)
    {
        _center = center;
        _form = FormView.Create(new(Title, Verb, LinkForm.Fields(path)), files, null);
        _test = Build.Action("Test connection", "Check the address, both identities and your access without opening the database", () => _ = TestAsync());
        _outcome.IsVisible = false;
        AutomationProperties.SetLiveSetting(_outcome, AutomationLiveSetting.Polite);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        _closing.Cancel();
        _closing.Dispose();
        _form.Dispose();
    }

    /// <summary>Shows the form until the user has connected or given up.</summary>
    /// <param name="dialogs">Dialogs of the window.</param>
    /// <param name="files">File dialogs.</param>
    /// <param name="center">Saved connections.</param>
    /// <param name="path">Invitation, or an empty string.</param>
    /// <returns>The connected database, or null.</returns>
    internal static async Task<LinkOpening?> ShowAsync(DialogHost dialogs, Files files, LinkCenter center, string path)
    {
        using var dialog = new LinkDialog(files, center, path);
        dialog._form.Corrected = dialogs.ClearFailure;
        var body = new StackPanel { Spacing = Build.Gap };
        body.Children.AddRange([dialog._form, dialog._outcome]);
        var options = new DialogOptions { Extra = [dialog._test], Start = path.Length == 0 ? null : () => dialog._form.Focus(LinkForm.PasswordField) };
        if (await dialogs.ShowAsync(Title, body, Verb, dialog.ConnectAsync, options))
        {
            return dialog._opening;
        }

        // A dialog that was closed while it was connecting must not leave a connection behind.
        if (dialog._opening is { } opening)
        {
            await opening.Session.DisposeAsync();
        }

        return null;
    }

    /// <summary>Connects with the entered values.</summary>
    /// <param name="progress">Receives the step.</param>
    /// <param name="cancellationToken">Stops the attempt.</param>
    /// <returns>Completion of the connection.</returns>
    /// <exception cref="InputException">A value is missing or not valid.</exception>
    private async Task ConnectAsync(IProgress<WorkProgress> progress, CancellationToken cancellationToken)
    {
        if (!_form.Validate())
        {
            throw new InputException("Correct the marked field.");
        }

        _outcome.IsVisible = false;
        var values = _form.Values;
        progress.Report(new("Connecting"));
        _opening = await Task.Run(
            async () =>
            {
                var invitation = LinkForm.Open(values);
                var session = await LinkSession.OpenAsync(invitation.Target, invitation.Identity(), cancellationToken).ConfigureAwait(false);
                var isRemembered = LinkForm.IsRemembered(values);
                if (isRemembered)
                {
                    _center.Save(invitation);
                }

                return new LinkOpening(session, invitation, isRemembered);
            },
            cancellationToken);
    }

    /// <summary>Checks the connection and shows the result below the fields.</summary>
    /// <returns>Completion of the check.</returns>
    private async Task TestAsync()
    {
        if (!_form.Validate())
        {
            return;
        }

        var values = _form.Values;
        var token = _closing.Token;
        _test.IsEnabled = false;
        Show("Connecting…", Palette.Muted);
        try
        {
            Show(await Task.Run(() => LinkForm.TryAsync(LinkForm.Open(values), token), token), Palette.Added);
        }
        catch (Exception error)
        {
            Show(ErrorText.For(error), Palette.Danger);
        }

        _test.IsEnabled = true;
        if (FocusFinder.Current(_test) is null)
        {
            // The button lost the keyboard while it was not enabled.
            _ = _test.Focus();
        }
    }

    /// <summary>Shows the state of the check.</summary>
    /// <param name="text">What happened.</param>
    /// <param name="color">Palette key.</param>
    private void Show(string text, string color)
    {
        _outcome.IsVisible = true;
        _outcome.Text = text;
        _ = Build.Paint(_outcome, TextBlock.ForegroundProperty, color);

        // In a low window the text is below the visible fields, and its place is known only after layout.
        _outcome.UpdateLayout();
        _outcome.BringIntoView();
    }
}
