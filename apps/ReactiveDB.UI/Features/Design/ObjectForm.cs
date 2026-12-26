// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Schema;
using ReactiveDB.UI.Shell;
using ReactiveDB.UI.State;

namespace ReactiveDB.UI.Features.Design;

/// <summary>A dialog that creates or changes one entry of a source and shows its statements.</summary>
/// <param name="Session">Source.</param>
/// <param name="Title">Title of the dialog.</param>
/// <param name="Action">Text of the button.</param>
/// <param name="Fields">Questions.</param>
/// <param name="Steps">Writes the statements.</param>
internal sealed record ObjectForm(IDataSession Session, string Title, string Action, IReadOnlyList<FormField> Fields, Func<FormValues, IReadOnlyList<DesignStep>> Steps)
{
    /// <summary>Gets the explanation above the questions.</summary>
    internal string Text { get; init; } = string.Empty;

    /// <summary>Gets a value indicating whether the dialog is wide.</summary>
    internal bool IsWide { get; init; }

    /// <summary>Gets the changed entry, or null when the dialog creates one.</summary>
    internal CatalogItem? Before { get; init; }

    /// <summary>Gets the function that names the entry after the change. The entry keeps its name by default.</summary>
    internal Func<FormValues, CatalogItem?>? After { get; init; }

    /// <summary>Gets the function that names a part of the changed entry before and after the change, or null when no part gets another name.</summary>
    internal Func<FormValues, (CatalogItem Before, CatalogItem After)>? RenamedPart { get; init; }

    /// <summary>Gets the function that writes what happened.</summary>
    internal Func<FormValues, string> Done { get; init; } = static _ => "Done.";

    /// <summary>Shows the dialog, runs the statements, and brings the explorer and the open pages up to date.</summary>
    /// <param name="shell">Application.</param>
    /// <returns>The entry after the change, or null when the dialog was closed.</returns>
    internal async Task<CatalogItem?> ShowAsync(AppShell shell)
    {
        if (Before is { } stored && !await DesignChange.CanChangeAsync(shell, Session, stored))
        {
            return null;
        }

        var values = await FormDialog.ShowAsync(shell, new(Title, Action, Fields)
        {
            Text = Text,
            IsWide = IsWide,
            Session = Session,
            Loss = WorkRequest.Repeat,
            Sql = values => Session.Dialect.Script(Steps(values)),
            Validate = Check,
            Submit = (values, progress, token) => DesignChange.RunAsync(shell, Session, Steps(values), null, progress, token),
        });
        if (values is null)
        {
            return null;
        }

        var after = After is null ? Before : After(values);
        await DesignChange.ShowAsync(shell, Session, Before, after, RenamedPart?.Invoke(values));
        shell.Work.Report(Done(values));
        return after;
    }

    /// <summary>Reports why the statements cannot be written.</summary>
    /// <param name="values">Answers.</param>
    /// <returns>The reason, or null.</returns>
    private string? Check(FormValues values)
    {
        try
        {
            return Steps(values).Count == 0 ? "Nothing differs from the stored definition." : null;
        }
        catch (ArgumentException error)
        {
            return State.ErrorText.For(error);
        }
    }
}
