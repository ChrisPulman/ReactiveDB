// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.State;
using ReactiveDB.UI.Views;

namespace ReactiveDB.UI.Shell;

/// <summary>Shows declarative forms.</summary>
internal static class FormDialog
{
    /// <summary>Shows a form until its action succeeds or the user cancels.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="spec">Description.</param>
    /// <returns>The submitted values, or null when the user canceled or continued in an editor.</returns>
    internal static async Task<FormValues?> ShowAsync(AppShell shell, FormSpec spec)
    {
        FormView? view = null;
        var edits = false;
        Action? edit = spec.Session is null || shell.OpenEditor is null ? null : () =>
        {
            edits = true;
            shell.Dialogs.Dismiss();
        };
        using var form = FormView.Create(spec, shell.Files, edit);
        view = form;
        form.Corrected = shell.Dialogs.ClearFailure;
        FormValues? values = null;
        var options = new DialogOptions { IsWide = spec.IsWide, IsDanger = spec.IsDanger, Loss = spec.Loss, Start = spec.Start.Length == 0 ? null : () => form.Focus(spec.Start) };
        var done = await shell.Dialogs.ShowAsync(
            spec.Title,
            form,
            spec.Action,
            async (progress, token) =>
            {
                await view.WhenLoadedAsync(token);
                values = Read(view, spec);
                if (spec.Reserves is { } source && shell.Work.Reserved(source) is { } running)
                {
                    throw new InputException($"Wait until this finishes, or cancel it: {running.Text}.");
                }

                if (spec.Submit is { } submit)
                {
                    await Task.Run(() => submit(values, progress, token), token);
                }
            },
            options);
        if (edits && spec.Session is { } session)
        {
            shell.OpenEditor!(session, form.Sql, null);
        }

        return done ? values : null;
    }

    /// <summary>Reads valid values.</summary>
    /// <param name="view">Form.</param>
    /// <param name="spec">Description.</param>
    /// <returns>The values.</returns>
    /// <exception cref="InputException">A value is missing or not valid.</exception>
    private static FormValues Read(FormView view, FormSpec spec)
    {
        if (!view.Validate())
        {
            throw new InputException("Correct the marked field.");
        }

        var values = view.Values;
        return spec.Validate?.Invoke(values) is { } problem ? throw new InputException(problem) : values;
    }
}
