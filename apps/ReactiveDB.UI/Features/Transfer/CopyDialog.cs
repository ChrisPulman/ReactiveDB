// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using ReactiveDB.UI.Data;
using ReactiveDB.UI.Data.Hub;
using ReactiveDB.UI.Data.Transfer;
using ReactiveDB.UI.Shell;

namespace ReactiveDB.UI.Features.Transfer;

/// <summary>Copies the rows of a table, view or query result from one open source to another.</summary>
internal static class CopyDialog
{
    /// <summary>Most remarks in the message after a copy.</summary>
    private const int ShownNotes = 200;

    /// <summary>Copies the rows into a new or existing table.</summary>
    /// <param name="target">Where the command was started.</param>
    /// <returns>Completion of the command.</returns>
    internal static async Task RunAsync(CommandTarget target)
    {
        var (shell, offer) = (target.Shell, ExportDialog.OfferOf(target));
        var sessions = Destinations(shell, offer?.Session);
        if (offer is null || sessions.Count == 0)
        {
            shell.Work.Report(offer is null ? "Only a script made of queries can be copied, because copying can run it again." : "Open a source that accepts changes first.");
            return;
        }

        using var view = CopyView.Create(shell, sessions, offer);
        var notes = new List<string>();
        var options = new Views.DialogOptions { IsWide = true, Ready = view.Store.Ready, Start = view.Start };
        await ImportDialog.StoreAsync(shell, $"Copy {offer.Name}", "Copy", view, view.Store, options, plan => Complete(plan, notes));
        await ReportAsync(shell, string.Empty, notes, false);
    }

    /// <summary>Lists the sources that accept rows. Combined sources, which are discarded when they are closed, come after the others, and the copied source comes last.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="source">Source of the rows, or null.</param>
    /// <returns>Sources.</returns>
    internal static List<IDataSession> Destinations(AppShell shell, IDataSession? source)
    {
        var sessions = new List<IDataSession>();
        var temporary = new List<IDataSession>();
        foreach (var session in shell.Sources.Items)
        {
            if (session.CanImport && !ReferenceEquals(session, source))
            {
                (session is HubSession ? temporary : sessions).Add(session);
            }
        }

        sessions.AddRange(temporary);
        if (source is { CanImport: true })
        {
            sessions.Add(source);
        }

        return sessions;
    }

    /// <summary>Explains what differs from the source.</summary>
    /// <param name="shell">Application.</param>
    /// <param name="summary">Outcome, or an empty string.</param>
    /// <param name="notes">Differences, which can be empty.</param>
    /// <param name="isLate">Whether the user has continued with something else since the copy started.</param>
    /// <returns>Completion of the message.</returns>
    internal static Task ReportAsync(AppShell shell, string summary, List<string> notes, bool isLate)
    {
        if (notes.Count == 0)
        {
            return Task.CompletedTask;
        }

        var text = string.Join('\n', notes.GetRange(0, Math.Min(notes.Count, ShownNotes)));
        if (notes.Count > ShownNotes)
        {
            text = $"{text}\nAnd {notes.Count - ShownNotes:N0} more.";
        }

        return shell.Dialogs.MessageAsync("What differs from the source", summary.Length == 0 ? text : $"{summary}\n{text}", isLate);
    }

    /// <summary>Adds the keys and indexes of the source. A reference is kept when the copy stays in the same source.</summary>
    /// <param name="plan">Copy.</param>
    /// <param name="notes">Receives explanations of what was left out.</param>
    /// <returns>Copy with the definition of a new table.</returns>
    private static ImportPlan Complete(ImportPlan plan, List<string> notes)
    {
        notes.Clear();
        return plan is { KeepsKeys: true, Mode: ImportMode.Create } ? plan with { Definition = TableCopy.Definition(plan, Resolve, new(true), notes) } : plan;

        CatalogItem? Resolve(CatalogItem target)
        {
            var isItself = plan.Rows.Table is { } source && (source.Item.Schema, source.Item.Name) == (target.Schema, target.Name);
            var kept = ReferenceEquals(plan.Rows.Origin, plan.Session) ? target : null;
            return isItself ? plan.Item : kept;
        }
    }
}
